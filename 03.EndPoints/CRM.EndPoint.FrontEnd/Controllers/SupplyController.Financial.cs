using System;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.ApplicationServices.Supplies.Dtos;
using CRM.Core.ApplicationServices.Supplies.Queries.GetSupplyFinancialHistory;
using CRM.Core.ApplicationServices.Supplies.Queries.PrepareSupplyFinancial;
using CRM.Core.ApplicationServices.Supplies.Queries.SearchSupplyFinancialOptions;
using CRM.Core.ApplicationServices.Supplies.Queries.PreviewSupplyFinancial;
using CRM.Core.ApplicationServices.Supplies.Commands.SaveSupplyVendorMapping;
using CRM.Core.ApplicationServices.Supplies.Commands.DeleteMissingSupplyFinancialMapping;
using CRM.Core.ApplicationServices.Supplies.Queries.GetSupplyPurchaseEdit;
using CRM.Core.ApplicationServices.Supplies.Commands.EditSupplyPurchaseDestination;
using CRM.Core.ApplicationServices.Supplies.Queries.GetSupplyReceiptEdit;
using CRM.Core.ApplicationServices.Supplies.Commands.EditSupplyReceiptDestination;
using CRM.Core.ApplicationServices.Supplies.Queries.PreviewSupplyDestinationDeletion;
using CRM.Core.ApplicationServices.Supplies.Commands.DeleteSupplyDestination;
using CRM.Core.ApplicationServices.Supplies.Commands.SubmitSupplyFinancial;
using CRM.Core.ApplicationServices.Supplies.Commands.SynchronizeSupplyDestination;
using CRM.Core.ApplicationServices.Supplies.Queries.GetSupplyDestinationSync;
using CRM.Core.Domain.Supplies.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CRM.EndPoint.FrontEnd.Controllers;

public partial class SupplyController
{

    [HttpGet, Authorize]
    public async Task<IActionResult> FinancialHistory(Guid sourceId, CancellationToken ct)
    {
        if (!await documentAccess.CanAsync("SupplyFactor", "View", sourceId, ct)) return Forbid();
        return await FinancialResponseAsync(() => requests.QueryAsync(new GetSupplyFinancialHistoryQuery(sourceId), ct));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize]
    public async Task<IActionResult> DeleteMissingFinancialMapping([FromBody] DeleteMissingSupplyFinancialMappingCommand input, CancellationToken ct)
    {
        if (input == null) return BadRequest("سابقه ارسال معتبر نیست.");
        if (!await documentAccess.CanAsync("SupplyFactor", "ExportExternal", input.SourceId, ct)) return Forbid();
        return await FinancialResponseAsync(() => requests.CommandAsync(input, ct));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize]
    public Task<IActionResult> PrepareFinancial([FromBody] SupplyFinancialRequest input, CancellationToken ct) =>
        FinancialInputAsync(input, () => requests.QueryAsync(new PrepareSupplyFinancialQuery(input), ct));

    [HttpGet, Authorize]
    public async Task<IActionResult> FinancialOptions(Guid externalSoftwareId, string search, bool items, CancellationToken ct)
    {
        if (!await documentAccess.HasAsync("SupplyFactor", "ExportExternal", ct)) return Forbid();
        return await FinancialResponseAsync(() => requests.QueryAsync(new SearchSupplyFinancialOptionsQuery(
            new SupplyFinancialRequest { ExternalSoftwareId = externalSoftwareId, Search = search }, items), ct));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize]
    public Task<IActionResult> SaveFinancialVendor([FromBody] SupplyFinancialRequest input, CancellationToken ct) =>
        FinancialInputAsync(input, () => requests.CommandAsync(new SaveSupplyVendorMappingCommand(input), ct));

    [HttpPost, ValidateAntiForgeryToken, Authorize]
    public Task<IActionResult> PreviewFinancial([FromBody] SupplyFinancialRequest input, CancellationToken ct) =>
        FinancialInputAsync(input, () => requests.QueryAsync(new PreviewSupplyFinancialQuery(input), ct));

    [HttpPost, ValidateAntiForgeryToken, Authorize]
    public Task<IActionResult> SubmitFinancial([FromBody] SupplyFinancialRequest input, CancellationToken ct) =>
        FinancialInputAsync(input, () => requests.CommandAsync(new SubmitSupplyFinancialCommand(input), ct));
    [HttpGet, Authorize]
    public Task<IActionResult> GetFinancialPurchaseEdit([FromQuery] SupplyDestinationKey key, CancellationToken ct) =>
        FinancialDestinationAsync(key, () => requests.QueryAsync(new GetSupplyPurchaseEditQuery(key), ct));

    [HttpGet, Authorize]
    public Task<IActionResult> GetFinancialReceiptEdit([FromQuery] SupplyDestinationKey key, CancellationToken ct) =>
        FinancialDestinationAsync(key, () => requests.QueryAsync(new GetSupplyReceiptEditQuery(key), ct));

    [HttpGet, Authorize]
    public Task<IActionResult> GetFinancialSynchronization([FromQuery] SupplyDestinationKey key, bool receiptOnly, CancellationToken ct) =>
        FinancialDestinationAsync(key, () => requests.QueryAsync(new GetSupplyDestinationSyncQuery(key, receiptOnly), ct), "SynchronizeExternal");

    [HttpPost, ValidateAntiForgeryToken, Authorize]
    public Task<IActionResult> SynchronizeFinancialDocument([FromBody] SupplyDestinationSyncRequest input, CancellationToken ct) =>
        FinancialDestinationAsync(input?.Key, () => requests.CommandAsync(new SynchronizeSupplyDestinationCommand(input), ct), "SynchronizeExternal");

    [HttpPost, ValidateAntiForgeryToken, Authorize]
    public Task<IActionResult> EditFinancialReceipt([FromBody] SupplyReceiptEditRequest input, CancellationToken ct) =>
        FinancialDestinationAsync(input?.Key, () => requests.CommandAsync(new EditSupplyReceiptDestinationCommand(input), ct));

    [HttpPost, ValidateAntiForgeryToken, Authorize]
    public Task<IActionResult> EditFinancialPurchase([FromBody] SupplyDestinationEditRequest input, CancellationToken ct) =>
        FinancialDestinationAsync(input?.Key, () => requests.CommandAsync(new EditSupplyPurchaseDestinationCommand(input), ct));

    [HttpGet, Authorize]
    public Task<IActionResult> PreviewFinancialDeletion([FromQuery] SupplyDestinationKey key, CancellationToken ct) =>
        FinancialDestinationAsync(key, () => requests.QueryAsync(new PreviewSupplyDestinationDeletionQuery(key), ct), "DeleteExternal");

    [HttpPost, ValidateAntiForgeryToken, Authorize]
    public Task<IActionResult> DeleteFinancialDocument([FromBody] DeleteSupplyDestinationCommand input, CancellationToken ct) =>
        input == null ? Task.FromResult<IActionResult>(BadRequest("سابقه ارسال معتبر نیست."))
            : FinancialDestinationAsync(input.Key, () => requests.CommandAsync(input, ct), "DeleteExternal");

    private async Task<IActionResult> FinancialDestinationAsync(SupplyDestinationKey key, Func<Task<SupplyResult>> run, string action = "EditExternal")
    {
        if (key == null || !await documentAccess.CanAsync("SupplyFactor", action, key.SourceId, HttpContext.RequestAborted)) return Forbid();
        return await FinancialResponseAsync(run);
    }

    private async Task<IActionResult> FinancialInputAsync(SupplyFinancialRequest input, Func<Task<SupplyResult>> run)
    {
        if (input == null || input.SupplyFactorId == Guid.Empty || input.ExternalSoftwareId == Guid.Empty)
            return BadRequest("فاکتور تأمین یا نرم‌افزار مقصد معتبر نیست.");
        if (!await documentAccess.CanAsync("SupplyFactor", "ExportExternal", input.SupplyFactorId, HttpContext.RequestAborted)) return Forbid();
        return await FinancialResponseAsync(run);
    }

    private async Task<IActionResult> FinancialResponseAsync(Func<Task<SupplyResult>> run)
    {
        if (!ModelState.IsValid)
            return BadRequest("اطلاعات انتقال معتبر نیست.");
        try
        {
            var result = await run();
            return result.Kind switch {
                SupplyResultKind.Succeeded => Ok(result.Data),
                SupplyResultKind.Missing => NotFound(result.Error),
                SupplyResultKind.Unauthorized => Unauthorized(),
                SupplyResultKind.Forbidden => Forbid(),
                _ => BadRequest(result.Error)
            };
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (DbUpdateException)
        {
            return Conflict("ثبت سند یا ارتباط آن تکمیل نشد. وضعیت انتقال را دوباره بررسی کنید.");
        }
        catch (System.Data.Common.DbException)
        {
            return StatusCode(503, "ارتباط با پایگاه داده مالی تکمیل نشد. وضعیت انتقال را دوباره بررسی کنید.");
        }
    }
}
