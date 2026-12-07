using CRM.Core.ApplicationServices.Workspaces.Queries.GetWorkspacePage;
using System;
using CRM.Core.Domain.AccessCatalog.Repositories;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.ApplicationServices.Supplies.Commands.AddPayment;
using CRM.Core.ApplicationServices.Supplies.Commands.AddSupply;
using CRM.Core.ApplicationServices.Supplies.Commands.AddSupplyFactor;
using CRM.Core.ApplicationServices.Supplies.Commands.DeleteSalesAllocation;
using CRM.Core.ApplicationServices.Supplies.Commands.DeleteSupplyAllocation;
using CRM.Core.ApplicationServices.Supplies.Commands.DeleteSupplyFactor;
using CRM.Core.ApplicationServices.Supplies.Commands.ProcessSupplyInvoice;
using CRM.Core.ApplicationServices.Supplies.Commands.SaveSalesAllocation;
using CRM.Core.ApplicationServices.Supplies.Commands.SaveSupplyAllocation;
using CRM.Core.ApplicationServices.Supplies.Commands.UpdatePayment;
using CRM.Core.ApplicationServices.Supplies.Commands.UpdateSupplyFactor;
using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.Supplies.Queries.GetDealSupplies;
using CRM.Core.ApplicationServices.Supplies.Queries.GetOrderHeadsBySupplier;
using CRM.Core.ApplicationServices.Supplies.Queries.GetPayment;
using CRM.Core.ApplicationServices.Supplies.Queries.GetReceivables;
using CRM.Core.ApplicationServices.Supplies.Queries.GetSalesFactorAllocations;
using CRM.Core.ApplicationServices.Supplies.Queries.GetSupplierFinancialSummary;
using CRM.Core.ApplicationServices.Supplies.Queries.GetSupplierOrders;
using CRM.Core.ApplicationServices.Supplies.Queries.GetSupplies;
using CRM.Core.ApplicationServices.Supplies.Queries.GetSupplyBaseData;
using CRM.Core.ApplicationServices.Supplies.Queries.GetSupplyDemands;
using CRM.Core.ApplicationServices.Supplies.Queries.GetSupplyFactor;
using CRM.Core.ApplicationServices.Supplies.Queries.GetSupplyFactorAllocations;
using CRM.Core.ApplicationServices.Supplies.Queries.GetSupplyFactors;
using CRM.Core.ApplicationServices.Supplies.Queries.GetSupplyPayments;
using CRM.Core.ApplicationServices.Supplies.Queries.GetSupplyProfit;
using CRM.Core.ApplicationServices.Supplies.Queries.SearchAllocationFactorItems;
using CRM.Core.ApplicationServices.Supplies.Queries.SearchAllocationSupplyItems;
using CRM.Core.ApplicationServices.Supplies.Queries.SearchSupplyFactors;
using CRM.Core.Domain.Attachments.Entities;
using CRM.Core.Domain.Payments.Entities;
using CRM.Core.Domain.Supplies.Entities;
using CRM.Core.Domain.Supplies.Models;
using CRM.EndPoint.FrontEnd.Models;
using GetAllBySelectedVModel = CRM.EndPoint.FrontEnd.Models.Supply.GetAllBySelectedVModel;
using Microsoft.AspNetCore.Authorization;
using CRM.EndPoint.FrontEnd.Security;
using CRM.Infrastructures.Sql;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;

namespace CRM.EndPoint.FrontEnd.Controllers;
[Authorize(Policy = "NotCustomerOnly")]
public partial class SupplyController(ICqrsDispatcher requests, DocumentAccessPolicy documentAccess, CRMContextDb db) : Controller
{
    private async Task<bool> ValidateLegacyPayment(Payment model, bool create, CancellationToken ct)
    {
        if (model == null) return false;
        if (create)
        {
            if (!await documentAccess.HasAsync("Payment", "Create", ct)) return false;
            if (documentAccess.IsEnforced("Payment") && model.Id != Guid.Empty) return false;
        }
        else if (!await documentAccess.CanAsync("Payment", "Edit", model.Id, ct)) return false;
        if (!await documentAccess.CanAsync("BankAccount", "View", model.FromAccountId, ct) ||
            !await documentAccess.CanAsync("BankAccount", "View", model.ToAccountId, ct)) return false;
        if (!await documentAccess.AllowsEveryAsync("SupplyFactor", "View",
            (model.PaymentSupplyFactors ?? []).Select(link => link.SupplyFactorId), ct)) return false;
        foreach (var link in model.PaymentSupplyFactors ?? [])
        {
            link.PaymentId = model.Id;
        }
        if (!create)
        {
            if (documentAccess.IsEnforced("Payment") || documentAccess.IsEnforced("BankAccount"))
            {
                var previous = await db.Payments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == model.Id, ct);
                if (previous == null ||
                    !await documentAccess.CanAsync("BankAccount", "View", previous.FromAccountId, ct) ||
                    !await documentAccess.CanAsync("BankAccount", "View", previous.ToAccountId, ct)) return false;
                if (documentAccess.IsEnforced("Payment"))
                {
                    model.UserCreatorID = previous.UserCreatorID;
                    model.UserCreator = previous.UserCreator;
                    model.CreateDate = previous.CreateDate;
                    model.CreateDateTxt = previous.CreateDateTxt;
                }
            }
            var previousIds = await db.PaymentSupplyFactors.AsNoTracking().Where(x => x.PaymentId == model.Id).Select(x => x.SupplyFactorId).ToListAsync(ct);
            if (!await documentAccess.AllowsEveryAsync("SupplyFactor", "View", previousIds, ct)) return false;
        }
        if (documentAccess.IsEnforced("Payment"))
        {
            // Request-linked payments must use the request payment workflow.
            if (model.RequestAmountPayments?.Any() == true ||
                await db.RequestAmountPayments.AnyAsync(x => x.PaymentId == model.Id, ct)) return false;
            model.RequestAmountPayments = null;
            model.IsDeleted = false;
            if (!await documentAccess.OwnsAttachmentsAsync(model.Id, model.Attachments?.Select(file => file.Id) ?? [], ct)) return false;
        }
        return true;
    }

    private Task<bool> CanSupplyFactor(string action, Guid id, CancellationToken ct) => documentAccess.CanAsync("SupplyFactor", action, id, ct);
    private async Task<bool> CanSupplyItem(string action, Guid id, CancellationToken ct)
    {
        if (!documentAccess.IsEnforced("SupplyFactor")) return true;
        var parent = await db.SupplyFactorItems.AsNoTracking().Where(x => x.Id == id).Select(x => (Guid?)x.SupplyFactorId).FirstOrDefaultAsync(ct);
        return parent.HasValue && await CanSupplyFactor(action, parent.Value, ct);
    }

    private async Task<bool> CanAllocationFactor(Guid? itemId, CancellationToken ct)
    {
        if (!itemId.HasValue || !documentAccess.IsEnforced("Factor")) return true;
        var parent = await db.FactorItems.AsNoTracking().Where(x => x.Id == itemId.Value)
            .Select(x => (Guid?)x.factorId).FirstOrDefaultAsync(ct);
        return parent.HasValue && await documentAccess.CanAsync("Factor", "Edit", parent.Value, ct);
    }

    private async Task<bool> CanAllocationWarehouse(Guid? warehouseId, Guid? productId, CancellationToken ct)
    {
        if (warehouseId.HasValue && !await documentAccess.CanAsync("Warehouse", "View", warehouseId.Value, ct)) return false;
        if (productId.HasValue && !await documentAccess.CanAsync("WarehouseProduct", "View", productId.Value, ct)) return false;
        return true;
    }

    private async Task<bool> CanAllocation(SupplyFactorAllocationRequest model, CancellationToken ct)
    {
        if (model == null) return false;
        if (!await CanAllocationWarehouse(model.WarehouseId, model.SourceWarehouseProductId, ct) ||
            !await CanAllocationFactor(model.FactorItemId, ct)) return false;
        if (model.SupplyFactorItemId != Guid.Empty && !await CanSupplyItem("ManageAllocations", model.SupplyFactorItemId, ct)) return false;
        if (model.SourceWarehouseProductId.HasValue)
        {
            var source = await db.WarehouseProducts.AsNoTracking().Where(p => p.Id == model.SourceWarehouseProductId.Value)
                .Select(p => p.SupplyFactorItemId).FirstOrDefaultAsync(ct);
            if (!source.HasValue || !await CanSupplyItem("ManageAllocations", source.Value, ct)) return false;
        }
        if (model.Id != Guid.Empty)
        {
            var old = await db.SupplyFactorItemAllocations.AsNoTracking().SingleOrDefaultAsync(x => x.Id == model.Id, ct);
            if (old == null || !old.SupplyFactorItemId.HasValue ||
                !await CanSupplyItem("ManageAllocations", old.SupplyFactorItemId.Value, ct) ||
                !await CanAllocationFactor(old.FactorItemId, ct) ||
                !await CanAllocationWarehouse(old.WarehouseId, old.SourceWarehouseProductId, ct)) return false;
        }
        else if (model.SupplyFactorItemId == Guid.Empty && !model.SourceWarehouseProductId.HasValue) return false;
        return true;
    }

    private async Task<bool> ValidateSupplyFactor(SupplyFactor model, bool create, CancellationToken ct)
    {
        if (!documentAccess.IsEnforced("SupplyFactor")) return true;
        if (model == null) return false;
        if (create)
        {
            if (model.Id != Guid.Empty || !await documentAccess.HasAsync("SupplyFactor", "Create", ct)) return false;
            if (model.Items?.Any(x => x.Id != Guid.Empty) == true) return false;
            model.IsDeleted = false;
        }
        else if (!await CanSupplyFactor("Edit", model.Id, ct)) return false;
        model.Deal = null;
        model.RequestAmountSupplyFactor = null;
        model.PaymentSupplyFactors = null;
        if (!await documentAccess.AllowsEveryAsync("OrderHead", "View",
            (model.SupplyFactorOrderHeads ?? []).Select(link => link.OrderHeadId), ct)) return false;
        if (!await documentAccess.OwnsAttachmentsAsync(model.Id, model.Attachments?.Select(file => file.Id) ?? [], ct)) return false;
        return true;
    }

    public class SupplyFactorAllocationRequest : CRM.Core.Domain.Supplies.Models.SupplyFactorAllocationRequest
    {
    }

    [Authorize]
    public async Task<IActionResult> SupplyFactor(CancellationToken cancellationToken)
    {
        if (!await documentAccess.HasViewAsync("SupplyFactor", cancellationToken)) return Forbid();
        return View(await requests.QueryAsync(new GetWorkspacePageQuery("Supply/SupplyFactor"), cancellationToken));
    }
    [Authorize]
    public async Task<IActionResult> Payment(CancellationToken cancellationToken)
    {
        if (!await documentAccess.HasViewAsync("Payment", cancellationToken)) return Forbid();
        return View(await requests.QueryAsync(new GetWorkspacePageQuery("Supply/Payment"), cancellationToken));
    }
    [CRM.EndPoint.FrontEnd.Security.CatalogPermission("Supply", "ViewProfit")]
    public async Task<IActionResult> Profit(CancellationToken cancellationToken) => View(await requests.QueryAsync(new GetWorkspacePageQuery("Supply/Profit"), cancellationToken));
    [CRM.EndPoint.FrontEnd.Security.CatalogPermission("Supply", "ViewDemand")]
    public async Task<IActionResult> Demand(CancellationToken cancellationToken) => View(await requests.QueryAsync(new GetWorkspacePageQuery("Supply/Demand"), cancellationToken));
    [HttpGet]
    public async Task<IActionResult> GetSupplyFactorAllocations(Guid id, CancellationToken cancellationToken = default)
    {
        if (!await CanSupplyFactor("View", id, cancellationToken)) return Forbid();
        return Map(await requests.QueryAsync(new GetSupplyFactorAllocationsQuery(id), cancellationToken));
    }

    [HttpGet]
    public async Task<IActionResult> SearchAllocationFactorItems(string search, Guid supplyFactorItemId, Guid? allocationId = null, CancellationToken cancellationToken = default)
    {
        if (!await CanSupplyItem("ManageAllocations", supplyFactorItemId, cancellationToken)) return Forbid();
        return Map(await requests.QueryAsync(new SearchAllocationFactorItemsQuery(search, supplyFactorItemId, allocationId), cancellationToken));
    }

    [HttpGet]
    public async Task<IActionResult> GetSalesFactorAllocations(Guid id, CancellationToken cancellationToken = default)
    {
        if (!await documentAccess.CanAsync("Factor", "View", id, cancellationToken)) return Forbid();
        return Map(await requests.QueryAsync(new GetSalesFactorAllocationsQuery(id), cancellationToken));
    }

    [HttpGet]
    public async Task<IActionResult> SearchAllocationSupplyItems(string search, Guid factorItemId, Guid? allocationId = null, CancellationToken cancellationToken = default)
    {
        if (!await CanAllocationFactor(factorItemId, cancellationToken)) return Forbid();
        return Map(await requests.QueryAsync(new SearchAllocationSupplyItemsQuery(search, factorItemId, allocationId), cancellationToken));
    }

    public async Task<IActionResult> GetPayment(Guid? paymentId, CancellationToken cancellationToken = default)
    {
        if (!paymentId.HasValue || !await documentAccess.CanAsync("Payment", "View", paymentId.Value, cancellationToken)) return Forbid();
        return Map(await requests.QueryAsync(new GetPaymentQuery(paymentId), cancellationToken));
    }

    public async Task<IActionResult> GetAllSupplyPaymentDt(CancellationToken cancellationToken = default)
    {
        if (!await documentAccess.HasViewAsync("Payment", cancellationToken)) return Forbid();
        try
        {
            var request = await ReadTableRequestAsync(false, false, cancellationToken);
            return Map(await requests.QueryAsync(new GetSupplyPaymentsQuery(request), cancellationToken));
        }
        catch (Exception)when (!cancellationToken.IsCancellationRequested)
        {
            return BadRequest();
        }
    }

    public async Task<IActionResult> GetSupplierFinancialSummary(Guid supplierId, CancellationToken cancellationToken = default)
    {
        if (!await documentAccess.HasAsync("SupplyFactor", "View", cancellationToken) || !await documentAccess.HasAsync("Supply", "View", cancellationToken) || !await documentAccess.HasAsync("Accountancy", "View", cancellationToken)) return Forbid();
        return Map(await requests.QueryAsync(new GetSupplierFinancialSummaryQuery(supplierId), cancellationToken));
    }

    public async Task<IActionResult> GetAllSupplyFactorsPartial(string search, Guid? dealId = null, CancellationToken cancellationToken = default)
    {
        if (!await documentAccess.HasViewAsync("SupplyFactor", cancellationToken)) return Forbid();
        return Map(await requests.QueryAsync(new GetSupplyFactorsQuery(search, dealId), cancellationToken), nameof(GetAllSupplyFactorsPartial));
    }

    [HttpPost]
    public async Task<IActionResult> GetAllSupplyFactorsTablePartial([FromBody] GetAllBySelectedVModel model, CancellationToken cancellationToken = default)
    {
        if (!await documentAccess.HasViewAsync("SupplyFactor", cancellationToken)) return Forbid();
        return Map(await requests.QueryAsync(new SearchSupplyFactorsQuery(model == null ? null : new SupplySelection(model.Search, model.SelectedIds)), cancellationToken), nameof(GetAllSupplyFactorsTablePartial));
    }

    public async Task<IActionResult> GetSupplyFactor(Guid id, CancellationToken cancellationToken = default)
    {
        if (!await CanSupplyFactor("View", id, cancellationToken)) return Forbid();
        return Map(await requests.QueryAsync(new GetSupplyFactorQuery(id), cancellationToken));
    }

    public async Task<IActionResult> GetSupplyBaseData(CancellationToken cancellationToken = default)
    {
        if (!await documentAccess.HasViewAsync("SupplyFactor", cancellationToken)) return Forbid();
        return Map(await requests.QueryAsync(new GetSupplyBaseDataQuery(), cancellationToken));
    }

    public async Task<IActionResult> GetGroupedOrdersBySupplier(CancellationToken cancellationToken = default)
    {
        return Map(await requests.QueryAsync(new GetSupplierOrdersQuery(), cancellationToken), nameof(GetGroupedOrdersBySupplier));
    }

    [HttpGet]
    public async Task<IActionResult> GetSupplies(Guid pfId, CancellationToken cancellationToken = default, bool includeActions = false)
    {
        if (!await documentAccess.HasViewAsync("Supply", cancellationToken)) return Forbid();
        if (!await documentAccess.CanAsync("PreFactor", "View", pfId, cancellationToken)) return Forbid();
        var result = await requests.QueryAsync(new GetSuppliesQuery(pfId), cancellationToken);
        if (!includeActions || result.Kind != SupplyResultKind.Succeeded) return Map(result);
        if (result.Data is not List<Supply> items) return BadRequest();

        var canEditParent = await documentAccess.CanAsync("PreFactor", "EditSupply", pfId, cancellationToken);
        var ids = items.Where(row => !row.IsDeleted).Select(row => row.Id).ToArray();
        IReadOnlySet<Guid> editableIds = new HashSet<Guid>(), deletableIds = new HashSet<Guid>();
        var canCreate = false;
        object baseData = null;
        if (canEditParent)
        {
            canCreate = await documentAccess.HasAsync("Supply", "Create", cancellationToken);
            editableIds = await documentAccess.AllowedIdsAsync("Supply", "Edit", ids, cancellationToken);
            deletableIds = await documentAccess.AllowedIdsAsync("Supply", "Delete", ids, cancellationToken);
            if (canCreate || editableIds.Count > 0)
            {
                var options = await requests.QueryAsync(new GetSupplyBaseDataQuery(), cancellationToken);
                if (options.Kind != SupplyResultKind.Succeeded) return Map(options);
                baseData = options.Data;
            }
        }

        return Ok(new { items, canCreate, editableIds, deletableIds, baseData });
    }

    [HttpPost]
    [CRM.EndPoint.FrontEnd.Security.CatalogPermission("Supply", "ViewProfit")]
    public async Task<IActionResult> GetSuppliesProfitDt(CancellationToken cancellationToken = default)
    {
        if (!await documentAccess.HasAsync("SupplyFactor", "View", cancellationToken) || !await documentAccess.HasAsync("Supply", "View", cancellationToken) || !await documentAccess.HasAsync("Accountancy", "View", cancellationToken)) return Forbid();
        try
        {
            var request = await ReadTableRequestAsync(true, true, cancellationToken);
            return Map(await requests.QueryAsync(new GetSupplyProfitQuery(request), cancellationToken));
        }
        catch (Exception)when (!cancellationToken.IsCancellationRequested)
        {
            return BadRequest();
        }
    }

    [CRM.EndPoint.FrontEnd.Security.CatalogPermission("Supply", "ViewDemand")]
    public async Task<IActionResult> GetSuppliesDemandsDt(CancellationToken cancellationToken = default)
    {
        if (!await documentAccess.HasAsync("SupplyFactor", "View", cancellationToken) || !await documentAccess.HasAsync("Supply", "View", cancellationToken) || !await documentAccess.HasAsync("Accountancy", "View", cancellationToken)) return Forbid();
        try
        {
            var request = await ReadTableRequestAsync(false, true, cancellationToken);
            return Map(await requests.QueryAsync(new GetSupplyDemandsQuery(request), cancellationToken));
        }
        catch (Exception)when (!cancellationToken.IsCancellationRequested)
        {
            return BadRequest();
        }
    }

    [HttpPost]
    public async Task<IActionResult> GetRpMotalebat(CancellationToken cancellationToken = default)
    {
        if (!await documentAccess.HasAsync("SupplyFactor", "View", cancellationToken) || !await documentAccess.HasAsync("Supply", "View", cancellationToken) || !await documentAccess.HasAsync("Accountancy", "View", cancellationToken)) return Forbid();
        try
        {
            var request = await ReadTableRequestAsync(false, true, cancellationToken);
            return Map(await requests.QueryAsync(new GetReceivablesQuery(request), cancellationToken));
        }
        catch (Exception)when (!cancellationToken.IsCancellationRequested)
        {
            return BadRequest();
        }
    }

    [HttpGet]
    public async Task<IActionResult> GetSuppliesDetails(Guid dealId, CancellationToken cancellationToken = default)
    {
        if (!await documentAccess.HasViewAsync("Supply", cancellationToken)) return Forbid();
        return Map(await requests.QueryAsync(new GetDealSuppliesQuery(dealId), cancellationToken), nameof(GetSuppliesDetails));
    }

    public async Task<IActionResult> GetOrderHeadsBySupplier(Guid supplierId, CancellationToken cancellationToken = default)
    {
        return Map(await requests.QueryAsync(new GetOrderHeadsBySupplierQuery(supplierId), cancellationToken));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddSupplyFactorAllocation([FromBody] SupplyFactorAllocationRequest model, CancellationToken cancellationToken = default)
    {
        if (!await CanAllocation(model, cancellationToken)) return Forbid();
        if (!ModelState.IsValid)
            return BadRequest("مقدار تخصیص باید مثبت و حداکثر دارای دو رقم اعشار باشد.");
        return Map(await requests.CommandAsync(new SaveSupplyAllocationCommand(model, null), cancellationToken));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateSupplyFactorAllocation([FromBody] SupplyFactorAllocationRequest model, CancellationToken cancellationToken = default)
    {
        if (!await CanAllocation(model, cancellationToken)) return Forbid();
        if (!ModelState.IsValid)
            return BadRequest("مقدار تخصیص باید مثبت و حداکثر دارای دو رقم اعشار باشد.");
        return Map(await requests.CommandAsync(new SaveSupplyAllocationCommand(model, model?.Id ?? Guid.Empty), cancellationToken));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddSalesFactorAllocation([FromBody] SupplyFactorAllocationRequest model, CancellationToken cancellationToken = default)
    {
        if (!await CanAllocation(model, cancellationToken)) return Forbid();
        if (!ModelState.IsValid)
            return BadRequest("مقدار تخصیص باید مثبت و حداکثر دارای دو رقم اعشار باشد.");
        return Map(await requests.CommandAsync(new SaveSalesAllocationCommand(model, null), cancellationToken));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateSalesFactorAllocation([FromBody] SupplyFactorAllocationRequest model, CancellationToken cancellationToken = default)
    {
        if (!await CanAllocation(model, cancellationToken)) return Forbid();
        if (!ModelState.IsValid)
            return BadRequest("مقدار تخصیص باید مثبت و حداکثر دارای دو رقم اعشار باشد.");
        return Map(await requests.CommandAsync(new SaveSalesAllocationCommand(model, model?.Id ?? Guid.Empty), cancellationToken));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteSupplyFactorAllocation([FromBody] SupplyFactorAllocationRequest model, CancellationToken cancellationToken = default)
    {
        if (!await CanAllocation(model, cancellationToken)) return Forbid();
        if (!ModelState.IsValid)
            return BadRequest();
        return Map(await requests.CommandAsync(new DeleteSupplyAllocationCommand(model), cancellationToken));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteSalesFactorAllocation([FromBody] SupplyFactorAllocationRequest model, CancellationToken cancellationToken = default)
    {
        if (!await CanAllocation(model, cancellationToken)) return Forbid();
        if (!ModelState.IsValid)
            return BadRequest();
        return Map(await requests.CommandAsync(new DeleteSalesAllocationCommand(model), cancellationToken));
    }

    [HttpPost]
    public async Task<IActionResult> AddSupplyFactor([FromBody] SupplyFactor model, CancellationToken cancellationToken = default)
    {
        if (!await ValidateSupplyFactor(model, true, cancellationToken)) return Forbid();
        if (!ModelState.IsValid)
            return BadRequest();
        return Map(await requests.CommandAsync(new AddSupplyFactorCommand(model), cancellationToken));
    }

    [HttpPost]
    public async Task<IActionResult> UpdateSupplyFactor([FromBody] SupplyFactor model, CancellationToken cancellationToken = default)
    {
        if (!await ValidateSupplyFactor(model, false, cancellationToken)) return Forbid();
        if (!ModelState.IsValid)
            return BadRequest();
        return Map(await requests.CommandAsync(new UpdateSupplyFactorCommand(model), cancellationToken));
    }

    public async Task<IActionResult> DeleteSupplyFactor(Guid id, CancellationToken cancellationToken = default)
    {
        if (!await CanSupplyFactor("Delete", id, cancellationToken)) return Forbid();
        if (!ModelState.IsValid)
            return BadRequest();
        return Map(await requests.CommandAsync(new DeleteSupplyFactorCommand(id), cancellationToken));
    }

    [HttpPost]
    public async Task<IActionResult> AddPayment([FromBody] Payment model, CancellationToken cancellationToken = default)
    {
        if (!await ValidateLegacyPayment(model, true, cancellationToken)) return Forbid();
        if (!ModelState.IsValid)
            return BadRequest();
        return Map(await requests.CommandAsync(new AddPaymentCommand(model), cancellationToken));
    }

    [HttpPost]
    public async Task<IActionResult> UpdatePayment([FromBody] Payment model, CancellationToken cancellationToken = default)
    {
        if (!await ValidateLegacyPayment(model, false, cancellationToken)) return Forbid();
        if (!ModelState.IsValid)
            return BadRequest();
        return Map(await requests.CommandAsync(new UpdatePaymentCommand(model), cancellationToken));
    }

    [HttpPost]
    public async Task<IActionResult> AddSupply([FromBody] List<Supply> model, CancellationToken cancellationToken = default)
    {
        if (model == null || model.Count == 0 || !ModelState.IsValid) return BadRequest();
        var ct = cancellationToken;
        if (model.Any(row => row.Id == Guid.Empty && row.IsDeleted) ||
            model.Any(row => row.Id == Guid.Empty) && !await documentAccess.HasAsync("Supply", "Create", ct)) return Forbid();

        var existing = model.Where(row => row.Id != Guid.Empty).ToArray();
        if (!await documentAccess.AllowsEveryAsync("PreFactor", "EditSupply", model.Select(row => row.PfId), ct) ||
            !await documentAccess.AllowsEveryAsync("Supply", "Edit", existing.Where(row => !row.IsDeleted).Select(row => row.Id), ct) ||
            !await documentAccess.AllowsEveryAsync("Supply", "Delete", existing.Where(row => row.IsDeleted).Select(row => row.Id), ct))
            return Forbid();

        var ids = existing.Select(row => row.Id).Distinct().ToArray();
        if (ids.Length > 0)
        {
            var originals = await db.Supplies.AsNoTracking().Where(row => ids.Contains(row.Id))
                .Select(row => new { row.Id, row.PfId, row.UserCreator, row.UserCreatorID }).ToDictionaryAsync(row => row.Id, ct);
            foreach (var row in existing)
            {
                if (!originals.TryGetValue(row.Id, out var old) || old.PfId != row.PfId) return Forbid();
                row.UserCreator = old.UserCreator;
                row.UserCreatorID = old.UserCreatorID;
            }
        }
        var itemIds = model.Where(row => row.PfItemId.HasValue).Select(row => row.PfItemId.Value).Distinct().ToArray();
        if (itemIds.Length > 0)
        {
            var parents = await db.PreFactorItems.AsNoTracking().Where(row => itemIds.Contains(row.Id))
                .ToDictionaryAsync(row => row.Id, row => row.PrefactorId, ct);
            if (model.Any(row => row.PfItemId.HasValue &&
                (!parents.TryGetValue(row.PfItemId.Value, out var parent) || parent != row.PfId))) return Forbid();
        }
        return Map(await requests.CommandAsync(new AddSupplyCommand(model), cancellationToken));
    }

    [HttpPost]
    public async Task<IActionResult> ProcessSupplyFactorWithAi([FromBody] Attachment attachment, CancellationToken ct)
    {
        if (!await documentAccess.HasAsync("SupplyFactor", "Create", ct)) return Forbid();
        return Map(await requests.CommandAsync(new ProcessSupplyInvoiceCommand(attachment), ct));
    }
    private IActionResult Map(SupplyResult result, string viewName = null)
    {
        if (result.Kind == SupplyResultKind.Unauthorized)
            return Unauthorized();
        if (result.Kind == SupplyResultKind.Invalid)
            return result.Error == null ? BadRequest() : BadRequest(result.Error);
        if (result.Kind == SupplyResultKind.Missing)
            return result.Error == null ? NotFound() : NotFound(result.Error);
        if (viewName != null)
        {
            object data = result.Data;
            if (viewName == nameof(GetAllSupplyFactorsPartial))
                data = ((System.Collections.Generic.List<SupplyFactorVModel>)result.Data).Select(row => new Models.Supply.SupplyFactorVModel { SupplyFactor = row.SupplyFactor, OrderSerials = row.OrderSerials, IsAllocationComplete = row.IsAllocationComplete }).ToList();
            if (viewName == nameof(GetGroupedOrdersBySupplier))
                data = ((System.Collections.Generic.List<GroupedOrdersBySupplierVModal>)result.Data).Select(row => new Models.Supply.GroupedOrdersBySupplierVModal { SupplierId = row.SupplierId, SupplierTxt = row.SupplierTxt, Products = row.Products.Select(p => new Models.Supply.ProductGroupVModel { Orders = p.Orders, OrderHead = p.OrderHead, SumWeight = p.SumWeight, ProductCode = p.ProductCode, ProductSmallName = p.ProductSmallName, UnitTxt = p.UnitTxt }).ToList() }).ToList();
            return PartialView(viewName, data);
        }

        return result.HasData ? Ok(result.Data) : Ok();
    }

    private async Task<SupplyTableRequest> ReadTableRequestAsync(bool tolerantPaging, bool includeFilters, CancellationToken cancellationToken)
    {
        var form = await Request.ReadFormAsync(cancellationToken);
        var rawStart = form["start"].FirstOrDefault();
        var rawLength = form["length"].FirstOrDefault();
        var start = tolerantPaging ? int.TryParse(rawStart, out var parsedStart) ? Math.Max(0, parsedStart) : 0 : Convert.ToInt32(rawStart ?? "0");
        var length = tolerantPaging ? int.TryParse(rawLength, out var parsedLength) ? parsedLength : 10 : Convert.ToInt32(rawLength ?? "10");
        var model = JsonConvert.DeserializeObject<FilterVModel>(form["model"].FirstOrDefault());
        var column = form["order[0][column]"].FirstOrDefault();
        var dateFilter = includeFilters && model?.filt?.DateFilterChk == true;
        var userFilter = includeFilters && model?.filt?.SelFilterChd == true;
        return new SupplyTableRequest(form["draw"].FirstOrDefault(), start, length, tolerantPaging && string.IsNullOrWhiteSpace(column) ? null : form[$"columns[{column}][name]"].FirstOrDefault(), form["order[0][dir]"].FirstOrDefault(), form["search[value]"].FirstOrDefault()?.Trim(), model?._type, dateFilter, null, null, userFilter, model?.filt?.selFilter?.ToString(), model?.filt?.fromDate, model?.filt?.toDate, dateFilter, model?.filt?.CusFilterChd == true ? model.filt.customerFilter?.ToString() : null);
    }
}
