using System;
using CRM.Core.Domain.AccessCatalog.Repositories;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.Workspaces.Queries.GetWorkspacePage;
using CRM.Core.ApplicationServices.RequestAmounts.Dtos;
using CRM.Core.Domain.RequestAmounts.Entities;
using CRM.Core.Domain.RequestAmounts.Enums;
using CRM.Core.Domain.Payments.Entities;
using CRM.Core.Domain.Querying;
using CRM.EndPoint.FrontEnd.Models.Supply;
using CRM.EndPoint.FrontEnd.Models;
using CRM.EndPoint.FrontEnd.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using CRM.EndPoint.FrontEnd.Security;
using CRM.Infrastructures.Sql;
using Microsoft.EntityFrameworkCore;
using CRM.Core.ApplicationServices.RequestAmounts.Commands.AddRequestAmount;
using CRM.Core.ApplicationServices.RequestAmounts.Commands.UpdateRequestAmount;
using CRM.Core.ApplicationServices.RequestAmounts.Commands.ChangeDocTypeRequestAmount;
using CRM.Core.ApplicationServices.RequestAmounts.Commands.SetAcceptedRequestAmount;
using CRM.Core.ApplicationServices.RequestAmounts.Commands.ChangeStatusRequestAmount;
using CRM.Core.ApplicationServices.RequestAmounts.Commands.AddPaymentByRequestAmount;
using CRM.Core.ApplicationServices.RequestAmounts.Commands.DeletePayment;
using CRM.Core.ApplicationServices.RequestAmounts.Commands.DeleteRequestAmount;
using CRM.Core.ApplicationServices.RequestAmounts.Queries.GetRequestAmountDetails;
using CRM.Core.ApplicationServices.RequestAmounts.Queries.GetRequestAmountList;
using CRM.Core.ApplicationServices.RequestAmounts.Queries.GetRequestsByPayment;
using CRM.Core.ApplicationServices.RequestAmounts.Queries.GetSelectedRequests;
using CRM.Core.ApplicationServices.RequestAmounts.Queries.GetRequestPaymentsTable;
using CRM.Core.ApplicationServices.RequestAmounts.Queries.GetRequestAmountsTable;

namespace CRM.EndPoint.FrontEnd.Controllers;
[Authorize(Policy = "NotCustomerOnly")]
public class RequestAmountController(ICqrsDispatcher dispatcher, DocumentAccessPolicy access, CRMContextDb db) : Controller
{
    private Task<bool> Can(string key, Guid id, CancellationToken ct) => access.CanAsync("RequestAmount", key, id, ct);
    private Task<bool> CanReadLinks(Guid id, CancellationToken ct) => CanReadLinks([id], ct);

    private async Task<bool> CanPayRequests(System.Collections.Generic.IEnumerable<Guid> requestIds, CancellationToken ct)
    {
        var ids = requestIds.Distinct().ToArray();
        return await access.AllowsEveryAsync("RequestAmount", "Pay", ids, ct) && await CanReadLinks(ids, ct);
    }

    private async Task<bool> CanReadLinks(Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return true;
        var targets = await db.RequestAmounts.AsNoTracking().Where(row => ids.Contains(row.Id))
            .Select(row => new { row.RequestAmountType, row.TargetPersonId }).ToListAsync(ct);
        if (targets.Count != ids.Length) return false;
        var cashiers = targets.Where(row => row.RequestAmountType == RequestAmountTypeEnum.تنخواه)
            .Select(row => row.TargetPersonId.GetValueOrDefault());
        if (!await access.AllowsEveryAsync("Cashier", "View", cashiers, ct)) return false;
        var orders = await db.RequestAmountOrderHeads.AsNoTracking().Where(row => ids.Contains(row.RequestAmountId))
            .Select(row => row.OrderHeadId).Distinct().ToListAsync(ct);
        if (!await access.AllowsEveryAsync("OrderHead", "View", orders, ct)) return false;
        var invoices = await db.RequestAmountSupplyFactors.AsNoTracking().Where(row => ids.Contains(row.RequestAmountId))
            .Select(row => row.SupplyFactorId).Distinct().ToListAsync(ct);
        return await access.AllowsEveryAsync("SupplyFactor", "View", invoices, ct);
    }

    private async Task<bool> CanReadCashierTarget(RequestAmount row, CancellationToken ct)
    {
        if (!access.IsEnforced("Cashier") || row.RequestAmountType != RequestAmountTypeEnum.تنخواه) return true;
        return row.TargetPersonId.HasValue && await access.CanAsync("Cashier", "View", row.TargetPersonId.Value, ct);
    }

    private async Task<bool> ValidateRequest(RequestAmount model, bool create, CancellationToken ct, Guid? pfId = null)
    {
        if (model == null || !await CanReadCashierTarget(model, ct)) return false;
        if (create)
        {
            if (!await access.HasAsync("RequestAmount", "Create", ct)) return false;
            if (access.IsEnforced("RequestAmount"))
            {
                if (model.Id != Guid.Empty) return false;
                model.IsDeleted = false;
                model.RequestStatus = RequestStatusEnum.ثبت_اولیه;
                model.AcceptedAmount = 0;
                model.AcceptedAmountPercent = null;
                model.RequestAmountPayments = null;
                model.Accountancy = null;
            }
        }
        else
        {
            if (!await Can("Edit", model.Id, ct) || !await CanReadLinks(model.Id, ct)) return false;
            if (access.IsEnforced("RequestAmount"))
            {
                var old = await db.RequestAmounts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == model.Id, ct);
                if (old == null || !await CanReadCashierTarget(old, ct)) return false;
                model.UserCreatorID = old.UserCreatorID;
                model.UserCreator = old.UserCreator;
                model.RequestStatus = old.RequestStatus;
                model.AcceptedAmount = old.AcceptedAmount;
                model.AcceptedAmountPercent = old.AcceptedAmountPercent;
                model.DocType = old.DocType;
                model.IsDeleted = old.IsDeleted;
                model.Accountancy = null;
                model.RequestAmountPayments = null;
            }
        }
        var orderIds = (model.RequestAmountOrderHeads ?? []).Select(link => link.OrderHeadId).Distinct().ToArray();
        if (create && pfId.HasValue)
        {
            var related = await access.ApplyPreFactorRelatedViewAsync(db.OrderHeads.AsNoTracking()
                .Where(row => !row.IsDeleted && row.Prefactor == pfId.Value && orderIds.Contains(row.Id)), ct);
            if (orderIds.Length == 0 || await related.CountAsync(ct) != orderIds.Length) return false;
        }
        else if (!await access.AllowsEveryAsync("OrderHead", "View", orderIds, ct)) return false;
        if (!await access.AllowsEveryAsync("SupplyFactor", "View", (model.RequestAmountSupplyFactor ?? []).Select(link => link.SupplyFactorId), ct)) return false;
        if (create && orderIds.Length > 0 && await CRM.Infrastructures.Sql.Orders.Repositories.OrderFinancialLock.Unlocked(
            db.OrderHeads.AsNoTracking().Where(row => orderIds.Contains(row.Id)), db).CountAsync(ct) != orderIds.Length) return false;
        foreach (var link in model.RequestAmountOrderHeads ?? [])
        {
            link.OrderHead = null;
            link.RequestAmount = null;
            link.RequestAmountId = model.Id;
        }
        foreach (var link in model.RequestAmountSupplyFactor ?? [])
        {
            link.SupplyFactor = null;
            link.RequestAmount = null;
            link.RequestAmountId = model.Id;
        }
        return true;
    }

    private async Task<bool> CanPayment(Payment model, CancellationToken ct)
    {
        if (model == null) return false;
        if (model.Id == Guid.Empty)
        {
            if (!await access.HasAsync("Payment", "Create", ct)) return false;
        }
        else if (!await access.CanAsync("Payment", "Edit", model.Id, ct)) return false;
        if (!await access.CanAsync("BankAccount", "View", model.FromAccountId, ct) ||
            !await access.CanAsync("BankAccount", "View", model.ToAccountId, ct)) return false;
        var requestIds = (model.RequestAmountPayments ?? []).Select(link => link.RequestAmountId).ToHashSet();
        foreach (var link in model.RequestAmountPayments ?? [])
        {
            link.RequestAmount = null;
            link.Payment = null;
            link.PaymentId = model.Id;
        }
        if (model.Id != Guid.Empty)
        {
            if (access.IsEnforced("BankAccount"))
            {
                var previous = await db.Payments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == model.Id, ct);
                if (previous == null ||
                    !await access.CanAsync("BankAccount", "View", previous.FromAccountId, ct) ||
                    !await access.CanAsync("BankAccount", "View", previous.ToAccountId, ct)) return false;
            }
            var oldIds = await db.RequestAmountPayments.Where(x => x.PaymentId == model.Id).Select(x => x.RequestAmountId).ToListAsync(ct);
            requestIds.UnionWith(oldIds);
        }
        if (!await CanPayRequests(requestIds, ct)) return false;
        if (access.IsEnforced("Payment"))
        {
            // Do not allow the request-payment workflow to take over a legacy supply payment.
            if (model.PaymentSupplyFactors?.Any() == true ||
                (model.Id != Guid.Empty && await db.PaymentSupplyFactors.AnyAsync(x => x.PaymentId == model.Id, ct))) return false;
            if (model.Id != Guid.Empty)
            {
                var old = await db.Payments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == model.Id, ct);
                if (old == null) return false;
                model.UserCreatorID = old.UserCreatorID;
                model.UserCreator = old.UserCreator;
                model.IsDeleted = old.IsDeleted;
            }
            else model.IsDeleted = false;
            model.PaymentSupplyFactors = null;
            if (!await access.OwnsAttachmentsAsync(model.Id, model.Attachments?.Select(file => file.Id) ?? [], ct)) return false;
        }
        return true;
    }

    [CatalogViewRequired("RequestAmount")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (!await access.HasViewAsync("RequestAmount", ct)) return Forbid();
        return View(await dispatcher.QueryAsync(new GetWorkspacePageQuery("RequestAmount"), ct));
    }
    [HttpPost]
    public async Task<IActionResult> AddRequestAmount([FromBody] RequestAmount model, CancellationToken ct, Guid? pfId = null)
    {
        if (!await ValidateRequest(model, true, ct, pfId)) return Forbid();
        return Map(await dispatcher.CommandAsync(new AddRequestAmountCommand(model), ct));
    }
    [HttpPost]
    public async Task<IActionResult> UpdateRequestAmount([FromBody] RequestAmount model, CancellationToken ct)
    {
        if (!await ValidateRequest(model, false, ct)) return Forbid();
        return Map(await dispatcher.CommandAsync(new UpdateRequestAmountCommand(model), ct));
    }
    [HttpPost]
    public async Task<IActionResult> ChangeDocTypeRequestAmount([FromBody] RequestAmount model, CancellationToken ct)
    {
        if (model == null) return BadRequest();
        if (!await Can("ChangeDocType", model.Id, ct)) return Forbid();
        return Map(await dispatcher.CommandAsync(new ChangeDocTypeRequestAmountCommand(model), ct));
    }
    [HttpPost]
    public async Task<IActionResult> SetAcceptedRequestAmount([FromBody] RequestAmount model, CancellationToken ct)
    {
        if (model == null) return BadRequest();
        if (!await Can("Approve", model.Id, ct)) return Forbid();
        if (access.IsEnforced("RequestAmount") && !await db.RequestAmounts.AnyAsync(x => x.Id == model.Id && x.RequestStatus == RequestStatusEnum.در_انتظار_تایید_مدیرعامل && model.AcceptedAmount > 0 && model.AcceptedAmount <= x.Amount, ct)) return BadRequest();
        return Map(await dispatcher.CommandAsync(new SetAcceptedRequestAmountCommand(model), ct));
    }
    public async Task<IActionResult> ChangeStatusRequestAmount(Guid id, RequestStatusEnum status, CancellationToken ct)
    {
        if (!await Can("ChangeStatus", id, ct)) return Forbid();
        if (!Enum.IsDefined(status)) return BadRequest();
        if (access.IsEnforced("RequestAmount"))
        {
            var row = await db.RequestAmounts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
            if (row == null) return NotFound();
            var from = row.RequestStatus;
            // A creator may submit a draft, but may not skip the approval/finance stages.
            if (from != RequestStatusEnum.ثبت_اولیه || status != RequestStatusEnum.در_انتظار_تایید_مدیرعامل)
            {
                if (from is RequestStatusEnum.در_انتظار_تایید_مدیرعامل or RequestStatusEnum.در_انتظار_ارسال_به_مالی)
                {
                    if (!await Can("Approve", id, ct)) return Forbid();
                }
                else if (!await Can("Pay", id, ct)) return Forbid();
                if (from == RequestStatusEnum.ثبت_اولیه) return Forbid();
            }
            if (status == RequestStatusEnum.پرداخت_شده &&
                (row.AcceptedAmount <= 0 || await db.RequestAmountPayments.Where(x => x.RequestAmountId == id).SumAsync(x => x.Amount, ct) < row.AcceptedAmount))
                return Conflict("مبلغ تایید شده هنوز کامل پرداخت نشده است.");
        }
        return Map(await dispatcher.CommandAsync(new ChangeStatusRequestAmountCommand(id, status), ct));
    }
    [HttpPost]
    [CatalogViewRequired("RequestAmount")]
    [CatalogViewRequired("Payment")]
    public async Task<IActionResult> AddPaymentByRequestAmount([FromBody] Payment model, CancellationToken ct)
    {
        if (!await CanPayment(model, ct)) return Forbid();
        return Map(await dispatcher.CommandAsync(new AddPaymentByRequestAmountCommand(model), ct));
    }
    public async Task<IActionResult> DeletePayment(Guid id, CancellationToken ct)
    {
        if (!await access.CanAsync("Payment", "Delete", id, ct)) return Forbid();
        if (access.IsEnforced("Payment") && (!await db.RequestAmountPayments.AnyAsync(x => x.PaymentId == id, ct) ||
            await db.PaymentSupplyFactors.AnyAsync(x => x.PaymentId == id, ct))) return Forbid();
        var requestIds = await db.RequestAmountPayments.Where(x => x.PaymentId == id).Select(x => x.RequestAmountId).ToListAsync(ct);
        if (requestIds.Count == 0 || !await CanPayRequests(requestIds, ct)) return Forbid();
        return Map(await dispatcher.CommandAsync(new DeletePaymentCommand(id), ct));
    }
    public async Task<IActionResult> DeleteRequestAmount(Guid id, CancellationToken ct)
    {
        if (!await Can("Delete", id, ct) || !await CanReadLinks(id, ct)) return Forbid();
        return Map(await dispatcher.CommandAsync(new DeleteRequestAmountCommand(id), ct));
    }
    [HttpPost]
    public async Task<IActionResult> GetAllPaymentsByRequestAmount([FromQuery] Guid id, CancellationToken ct)
    {
        if (!await Can("View", id, ct) || !await access.HasViewAsync("Payment", ct)) return Forbid();
        var result = await dispatcher.QueryAsync(new GetRequestPaymentsTableQuery(id, await ReadTableAsync(ct)), ct);
        return Json(new { result.Draw, result.RecordsTotal, result.RecordsFiltered,
            data = result.Data.Select(row => new { row.Payment, row.RequestPaymentAmount,
                capabilities = new { row.CanEdit, row.CanDelete } }) });
    }
    [HttpPost]
    public async Task<IActionResult> GetCartableRequestAmountsPartial([FromBody] CartableRequestAmountFilterVModel model, CancellationToken ct)
    {
        if (!(await access.GetCartableAccessAsync(ct)).RequestAmount) return Forbid();
        if (model == null || !ModelState.IsValid || model.Type is not (-1 or 1 or 2 or 3) ||
            model.Page < 1 || (model.Kind.HasValue && !Enum.IsDefined(model.Kind.Value))) return BadRequest();
        if (model.filt != null) model.filt.CusFilterChd = false;
        return Ok(await dispatcher.QueryAsync(new GetRequestAmountListQuery(model.Type,
            model.serVal, null, model.Kind, model.Page, model.ToApplicationFilter()), ct));
    }

    public async Task<IActionResult> GetAllRequestAmountsPartial(int type = -1, string search = "", Guid? orderHeadId = null, CancellationToken ct = default, Guid? pfId = null)
    {
        if (!await access.HasViewAsync("RequestAmount", ct)) return Forbid();
        if (pfId.HasValue)
        {
            if (!orderHeadId.HasValue) return Forbid();
            var related = await access.ApplyPreFactorRelatedViewAsync(db.OrderHeads.AsNoTracking()
                .Where(row => !row.IsDeleted && row.Id == orderHeadId.Value && row.Prefactor == pfId.Value), ct);
            if (!await related.AnyAsync(ct)) return Forbid();
        }
        else if (orderHeadId.HasValue && !await access.CanAsync("OrderHead", "View", orderHeadId.Value, ct)) return Forbid();
        return Ok(await dispatcher.QueryAsync(new GetRequestAmountListQuery(type, search, orderHeadId), ct));
    }
    public async Task<IActionResult> GetRequestAmount(Guid id, CancellationToken ct)
    {
        if (!await Can("View", id, ct)) return Forbid();
        if (!await CanReadLinks(id, ct)) return Forbid();
        return Ok(await dispatcher.QueryAsync(new GetRequestAmountDetailsQuery(id), ct));
    }
    [HttpPost]
    public async Task<IActionResult> GetRequestsAmountByFilteredIds([FromBody] GetAllBySelectedVModel model, CancellationToken ct)
    {
        if (model == null) return BadRequest();
        if (!await access.HasViewAsync("RequestAmount", ct) || !await access.HasAsync("Payment", "Create", ct)) return Forbid();
        if (!await CanPayRequests(model.FilterIds ?? [], ct)) return Forbid();
        var data = await dispatcher.QueryAsync(new GetSelectedRequestsQuery(model.FilterIds ?? []), ct);
        return data.Error == null ? Ok(data.Data) : BadRequest(data.Error);
    }

    [HttpGet]
    public async Task<IActionResult> GetRequestAmountsWithPaidAmountByPayment(Guid paymentId, CancellationToken ct)
    {
        if (!await access.CanAsync("Payment", "View", paymentId, ct)) return Forbid();
        return Ok(await dispatcher.QueryAsync(new GetRequestsByPaymentQuery(paymentId), ct));
    }
    public async Task<IActionResult> GetAllRequestAmountsDt(CancellationToken ct)
    {
        if (!await access.HasViewAsync("RequestAmount", ct)) return Forbid();
        return Json(await dispatcher.QueryAsync(new GetRequestAmountsTableQuery(await ReadTableAsync(ct)), ct));
    }
    private IActionResult Map(RequestAmountOutcome result) => result.Message == null ? StatusCode(result.Status) : StatusCode(result.Status, result.Message);
    private async Task<TableRequest> ReadTableAsync(CancellationToken ct)
    {
        var form = await Request.ReadFormAsync(ct);
        int.TryParse(form["start"], out var start);
        var length = int.TryParse(form["length"], out var value) ? value : 10;
        var column = form["order[0][column]"].FirstOrDefault();
        return new(form["draw"].FirstOrDefault(), start, length, form[$"columns[{column}][name]"].FirstOrDefault(), form["order[0][dir]"].FirstOrDefault(), form["search[value]"].FirstOrDefault()?.ToLower().Trim());
    }
}
