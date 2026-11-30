using System;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.EndPoint.FrontEnd.Services.Accountancies;
using CRM.EndPoint.FrontEnd.Services.SepidarServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace CRM.EndPoint.FrontEnd.Controllers;

[Route("DepositFinancial/[action]")]
[Authorize(Roles = "مدیر مالی,کارشناس مالی,مدیر ارشد,مدیر عامل")]
public sealed class DepositFinancialController(DepositFinancialService service, UserManager<AppUser> users,
    ILogger<DepositFinancialController> logger, CRM.EndPoint.FrontEnd.Security.DocumentAccessPolicy access) : Controller
{
    [HttpGet]
    public Task<IActionResult> History(Guid id, CancellationToken ct) =>
        RespondAsync(id, ct, () => service.HistoryAsync(id, ct));

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Prepare([FromBody] DepositTransferRequest request, CancellationToken ct) =>
        request == null ? InvalidRequest() : RespondAsync(request.Id, ct, () => service.PrepareAsync(request, ct));

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Preview([FromBody] DepositTransferRequest request, CancellationToken ct) =>
        request == null ? InvalidRequest() : RespondAsync(request.Id, ct, () => service.PreviewAsync(request, ct));

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> SaveCustomerMapping([FromBody] DepositTransferRequest request, CancellationToken ct) =>
        request == null ? InvalidRequest() : RespondAsync(request.Id, ct, async () => new {
            Id = await service.SaveCustomerMappingAsync(request, await GetActorAsync(), ct)
        });

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> SaveBankMapping([FromBody] DepositTransferRequest request, CancellationToken ct) =>
        request == null ? InvalidRequest() : RespondAsync(request.Id, ct, async () => new {
            Id = await service.SaveBankMappingAsync(request, await GetActorAsync(), ct)
        });

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Submit([FromBody] DepositTransferRequest request, CancellationToken ct) =>
        request == null ? InvalidRequest() :
            RespondAsync(request.Id, ct, async () => await service.SubmitAsync(request, await GetActorAsync(), ct));

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> PrepareChequeOperation([FromBody] DepositChequeOperationRequest request, CancellationToken ct) =>
        request == null ? InvalidRequest() : RespondAsync(request.Id, ct, () => service.PrepareChequeOperationAsync(request, ct));

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> PreviewChequeOperation([FromBody] DepositChequeOperationRequest request, CancellationToken ct) =>
        request == null ? InvalidRequest() : RespondAsync(request.Id, ct, () => service.PreviewChequeOperationAsync(request, ct));

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> SubmitChequeOperation([FromBody] DepositChequeOperationRequest request, CancellationToken ct) =>
        request == null ? InvalidRequest() :
            RespondAsync(request.Id, ct, async () => await service.SubmitChequeOperationAsync(request, ct));

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> PreviewMaintenance([FromBody] DepositMaintenanceRequest request, CancellationToken ct) =>
        request == null ? InvalidRequest() : RespondAsync(request.Id, ct, () => service.PreviewMaintenanceAsync(request, ct));

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> SubmitMaintenance([FromBody] DepositMaintenanceRequest request, CancellationToken ct) =>
        request == null ? InvalidRequest() : RespondAsync(request.Id, ct, () => service.SubmitMaintenanceAsync(request, ct));

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> PreviewSynchronization([FromBody] DepositSynchronizationRequest request, CancellationToken ct) =>
        request == null ? InvalidRequest() : RespondAsync(request.Id, ct, () => service.PreviewSynchronizationAsync(request, ct));

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> SubmitSynchronization([FromBody] DepositSynchronizationRequest request, CancellationToken ct) =>
        request == null ? InvalidRequest() : RespondAsync(request.Id, ct, () => service.SubmitSynchronizationAsync(request, ct));

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> DeleteMissing([FromBody] DepositTransferRequest request, CancellationToken ct) =>
        request == null ? InvalidRequest() : RespondAsync(request.Id, ct, async () => {
            await service.DeleteMissingAsync(request.Id, request.SoftwareId, ct);
            return new { Deleted = true };
        });

    private async Task<AppUser> GetActorAsync() =>
        await users.GetUserAsync(User)
        ?? throw new SepidarTransferValidationException("کاربر جاری شناسایی نشد.");

    private Task<IActionResult> InvalidRequest() =>
        Task.FromResult<IActionResult>(BadRequest("اطلاعات ارسال واریزی معتبر نیست."));

    private async Task<IActionResult> RespondAsync(Guid id, CancellationToken ct, Func<Task<object>> action)
    {
        if (!ModelState.IsValid) return BadRequest("اطلاعات ارسال واریزی معتبر نیست.");
        // Financial transfer is not the catalog's cheque-transfer operation.
        // Preserve the dedicated legacy role boundary until an export grant is registered;
        // never allow it to bypass the source Accountancy.View record scope.
        if (!await access.CanAsync("Accountancy", "View", id, ct)) return Forbid();
        try { return Ok(await action()); }
        catch (SepidarTransferValidationException exception) { return BadRequest(exception.Message); }
        catch (OperationCanceledException) when (HttpContext.RequestAborted.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            logger.LogError("Deposit financial operation {Action} failed ({TraceId}). {ExceptionType}\n{StackTrace}",
                ControllerContext.ActionDescriptor?.ActionName, HttpContext.TraceIdentifier,
                exception.GetType().FullName, exception.StackTrace);
            return StatusCode(500, "انجام عملیات ارتباط مالی ممکن نشد. دوباره تلاش کنید.");
        }
    }
}
