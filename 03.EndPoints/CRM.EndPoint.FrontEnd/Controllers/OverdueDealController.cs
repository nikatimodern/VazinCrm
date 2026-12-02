using System;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Claims;
using System.Linq;
using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.Workspaces.Queries.GetWorkspacePage;
using CRM.Core.ApplicationServices.OverdueDeals.Queries.GetOverdueDeals;
using CRM.Core.ApplicationServices.OverdueDeals.Queries.GetOverdueDealDetails;
using CRM.Core.ApplicationServices.OverdueDeals.Commands.UpdateOverdueFollowUp;
using CRM.Core.Domain.Deals.Enums;
using CRM.EndPoint.FrontEnd.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CRM.EndPoint.FrontEnd.Controllers;
[Authorize(Policy = "NotCustomerOnly")]
public sealed class OverdueDealController(ICqrsDispatcher requests, IAccessScopeService accessScopes,
    IDocumentAccess documentAccess) : Controller
{

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (!await documentAccess.HasAnyAsync("Deal", "ViewOverdue", ct)) return Forbid();
        ViewBag.CanFilterSalesExperts =
            await accessScopes.GetEffectiveScopeAsync(UserId, "Deal.ViewOverdue", ct) != AccessScopes.Own;
        ViewBag.CanManageFollowUp = await accessScopes.GetEffectiveScopeAsync(UserId, "Deal.ManageFollowUp", ct) != AccessScopes.None;
        return View(await requests.QueryAsync(new GetWorkspacePageQuery("OverdueDeal"), ct));
    }

    [HttpPost]
    public async Task<IActionResult> GetOverdueDeals([FromBody] FilterVModel model,
        DateTime? startDate, DateTime? endDate, string sortBy = "createDate",
        string sortDirection = "desc", bool withFollowUp = false, CancellationToken ct = default)
    {

        var access = await accessScopes.GetDealOwnerAccessAsync(UserId, "Deal.ViewOverdue", ct);
        {
            if (access.AllowedOwnerIds is { Length: 0 }) return Forbid();
        }
        var result = await requests.QueryAsync(new GetOverdueDealsQuery(model.ToApplicationFilter(),
            startDate, endDate, sortBy, sortDirection, withFollowUp,
            access.AllowedOwnerIds, access.ExcludedOwnerIds, true), ct);
        var followUpAccess = await accessScopes.GetDealOwnerAccessAsync(UserId, "Deal.ManageFollowUp", ct);
        var statusAccess = await accessScopes.GetDealOwnerAccessAsync(UserId, "Deal.ChangeStatus", ct);
        foreach (var row in result.Data)
        {
            row.CanManageFollowUp = followUpAccess.Allows(row.UserCreatorID);
            row.CanChangeStatus = statusAccess.Allows(row.UserCreatorID);
        }
        return Ok(result);
    }

    [HttpGet]
    public async Task<IActionResult> GetOverdueDealDetails(Guid id, CancellationToken ct)
    {

        var access = await accessScopes.GetDealOwnerAccessAsync(UserId, "Deal.ViewOverdue", ct);
        {
            if (access.AllowedOwnerIds is { Length: 0 }) return Forbid();
            if (!await documentAccess.CanAsync("Deal", "ViewOverdue", id, ct))
                return Forbid();
        }
        var result = await requests.QueryAsync(new GetOverdueDealDetailsQuery(id,
            access.AllowedOwnerIds, access.ExcludedOwnerIds, true), ct);
        if (result is null) return NotFound();
        result.CanChangeStatus = await accessScopes.CanAccessDealAsync(UserId, "Deal.ChangeStatus", id, ct);
        return Ok(result);
    }

    [HttpPost]
    public async Task<IActionResult> UpdateFollowUp([FromBody] OverdueFollowUpRequest request,
        CancellationToken cancellationToken)
    {
        if (request == null)
            return BadRequest(new { message = "توضیحات پیگیری نباید بیشتر از ۴۰۰۰ نویسه باشد." });

        if ((!await documentAccess.CanAsync("Deal", "ViewOverdue", request.Id, cancellationToken) ||
             !await accessScopes.CanAccessDealAsync(UserId, "Deal.ManageFollowUp", request.Id, cancellationToken) ||
             (request.Status != DealStatusEnum.باز &&
              !await accessScopes.CanAccessDealAsync(UserId, "Deal.ChangeStatus", request.Id, cancellationToken))))
            return Forbid();
        var result = await requests.CommandAsync(new UpdateOverdueFollowUpCommand(
            request.Id, request.FollowUpDate, request.Status, request.Note), cancellationToken);
        return result.Message == null ? StatusCode(result.Status) :
            StatusCode(result.Status, new { message = result.Message });
    }

}

public sealed class OverdueFollowUpRequest
{
    public Guid Id { get; set; }
    public string FollowUpDate { get; set; }
    public DealStatusEnum Status { get; set; }
    public string Note { get; set; }
}
