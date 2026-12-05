using System;
using System.Collections.Generic;
using System.Linq;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.EndPoint.FrontEnd.Security;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.Customers.Dtos;
using CRM.Core.Domain.Customers.Entities;
using CRM.Core.Domain.Customers.Repositories;
using CRM.EndPoint.FrontEnd.Models.Customer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using CRM.Infrastructures.Sql;
using Microsoft.EntityFrameworkCore;
using CRM.Core.ApplicationServices.Customers.Queries.GetCustomersPage;
using CRM.Core.ApplicationServices.Customers.Queries.SearchCustomerOptions;
using CRM.Core.ApplicationServices.Customers.Queries.GetCustomerSuppliers;
using CRM.Core.ApplicationServices.Customers.Queries.GetRelatedCustomers;
using CRM.Core.ApplicationServices.Customers.Queries.GetCustomerProfile;
using CRM.Core.ApplicationServices.Customers.Queries.GetCustomerDetail;
using CRM.Core.ApplicationServices.Customers.Queries.CheckCustomerRegistration;
using CRM.Core.ApplicationServices.Customers.Queries.FindDuplicateCustomers;
using CRM.Core.ApplicationServices.Customers.Queries.GetJuridicalCustomerTable;
using CRM.Core.ApplicationServices.Customers.Queries.GetIndividualCustomerTable;
using CRM.Core.ApplicationServices.Customers.Queries.GetCustomerCards;
using CRM.Core.ApplicationServices.Customers.Queries.SearchCustomerCards;
using CRM.Core.ApplicationServices.Customers.Queries.GetCustomerUserNames;
using CRM.Core.ApplicationServices.Customers.Queries.GetCustomerSummaries;
using CRM.Core.ApplicationServices.Customers.Queries.GetCustomer;
using CRM.Core.ApplicationServices.Customers.Queries.GetCustomerByMobile;
using CRM.Core.ApplicationServices.Customers.Queries.GetCustomerExperts;
using CRM.Core.ApplicationServices.Customers.Queries.GetCustomerPhonebook;
using CRM.Core.ApplicationServices.Customers.Queries.GetCustomerSepidarInvoices;
using CRM.Core.ApplicationServices.PreFactors.Queries.GetRelatedPreFactors;
using CRM.Core.ApplicationServices.Customers.Queries.GetPreFactorUsers;
using CRM.Core.ApplicationServices.Customers.Commands.RemoveCustomerExpert;
using CRM.Core.ApplicationServices.Customers.Commands.AssignCustomerExperts;
using CRM.Core.ApplicationServices.Customers.Commands.DeleteCustomer;
using CRM.Core.ApplicationServices.Customers.Commands.AcceptCustomer;
using CRM.Core.ApplicationServices.Customers.Commands.AddCustomerToCurrentUser;
using CRM.Core.ApplicationServices.Customers.Commands.UpdateCustomer;
using CRM.Core.ApplicationServices.Customers.Commands.CreateCustomer;
using CRM.Core.ApplicationServices.Customers.Commands.NormalizeCustomers;
using CRM.Core.ApplicationServices.Customers.Commands.ChangePreFactorUsers;

namespace CRM.EndPoint.FrontEnd.Controllers;

[Authorize]
public sealed class CustomerController(
    ICqrsDispatcher requests, ICustomerRepository customers, DocumentAccessPolicy documentAccess, CRMContextDb db) : Controller
{
    private const bool Enforce = true;

    private Task<bool> CanAccessAsync(string permission, Guid personId, CancellationToken ct) =>
        documentAccess.CanCustomerAsync(personId, permission, ct);

    private Task<bool> HasPermissionAsync(string key, CancellationToken ct) =>
        documentAccess.HasAsync("Customer", key, ct);

    [Authorize]
    public async Task<IActionResult> Index(int roleType = -1, CancellationToken cancellationToken = default)
    {
        if (!await documentAccess.HasViewAsync("Customer", cancellationToken)) return Forbid();
        ViewBag.AllowCreate = !Enforce || await documentAccess.HasCapabilityAsync("Customer", "Create", cancellationToken);
        ViewBag.AllowEdit = !Enforce || await documentAccess.HasCapabilityAsync("Customer", "Edit", cancellationToken);
        ViewBag.ScopeEnforced = Enforce;
        var user = await requests.QueryAsync(new GetCustomersPageQuery(), cancellationToken);
        ViewBag.SubTitle = " فرم ثبت شخص"; ViewBag.Head = "Customer";
        ViewBag.DirectoryRoleType = roleType;
        ViewBag.DirectoryTitle = roleType == 1 ? "مشتریان" : roleType == 2 ? "تأمین‌کنندگان" : "اشخاص";
        ViewBag.DirectorySubtitle = roleType == 1 ? "فهرست مشتریان" : roleType == 2 ? "فهرست تأمین‌کنندگان" : "مشتریان و تأمین‌کنندگان";
        return View(user);
    }
    [Authorize, HttpPost]
    public async Task<IActionResult> RemoveUserCustomer([FromBody] UserCustomer model, CancellationToken cancellationToken)
    {
        if (model is null || model.CustomerId == Guid.Empty) return BadRequest();
        if (!await CanAccessAsync("ManageExperts", model.CustomerId, cancellationToken)) return Forbid();
        return await Mutation(requests.CommandAsync(new RemoveCustomerExpertCommand(model.CustomerId, model.UserId), cancellationToken), cancellationToken);
    }
    [Authorize, HttpPost]
    public async Task<IActionResult> AddSelsToCustomers([FromBody] SelsCustomerVModel model, CancellationToken cancellationToken)
    {
        if (model is null || model.customerId == Guid.Empty) return BadRequest();
        if (!await CanAccessAsync("ManageExperts", model.customerId, cancellationToken)) return Forbid();
        return await Mutation(requests.CommandAsync(new AssignCustomerExpertsCommand(model.customerId, model.selExperts), cancellationToken), cancellationToken);
    }
    [Authorize, HttpGet]
    public async Task<IActionResult> GetCustomerOp(string search, int? roleType, CancellationToken cancellationToken)
    {
        if (!await documentAccess.HasViewAsync("Customer", cancellationToken)) return Forbid();
        return Ok(await requests.QueryAsync(new SearchCustomerOptionsQuery(search, roleType), cancellationToken));
    }
    [Authorize, HttpGet]
    public async Task<IActionResult> GetSuppliers(CancellationToken cancellationToken)
    {
        if (!await documentAccess.HasViewAsync("Customer", cancellationToken)) return Forbid();
        return Ok(await requests.QueryAsync(new GetCustomerSuppliersQuery(), cancellationToken));
    }
    [Authorize, HttpGet]
    public async Task<IActionResult> GetCustomerRel(Guid Id, CancellationToken cancellationToken)
    {
        if (!await CanAccessAsync("View", Id, cancellationToken)) return Forbid();
        var data = await requests.QueryAsync(new GetRelatedCustomersQuery(Id), cancellationToken);
        return data.Count == 0 ? Ok(null) : PartialView("DuplicatePartialDetail", data);
    }
    [HttpGet]
    public async Task<IActionResult> CustomerProfile(Guid id, CancellationToken cancellationToken)
    {
        if (!await CanAccessAsync("View", id, cancellationToken)) return Forbid();
        var result = await requests.QueryAsync(new GetCustomerProfileQuery(id), cancellationToken);
        return result.Status switch
        {
            400 => BadRequest(),
            403 => Forbid(),
            404 => NotFound(),
            _ => View(new CustomerPanelVModel { CustomerId = result.Id, CustomerName = result.Name, SelExpertRel = result.SalesExperts })
        };
    }
    [Authorize, HttpGet]
    public async Task<IActionResult> CustomerDetail(Guid id, CancellationToken cancellationToken)
    {
        if (!await CanAccessAsync("View", id, cancellationToken)) return Forbid();
        var data = await requests.QueryAsync(new GetCustomerDetailQuery(id), cancellationToken);
        if (id == Guid.Empty) return BadRequest();
        ViewBag.CustomerId = id;
        ViewBag.CanManageExperts = await CanAccessAsync("ManageExperts", id, cancellationToken);
        return View(data);
    }
    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AbortCustomer(Guid id, CancellationToken cancellationToken)
    {
        if (!await CanAccessAsync("Delete", id, cancellationToken)) return Forbid();
        return await Mutation(requests.CommandAsync(new DeleteCustomerCommand(id), cancellationToken), cancellationToken);
    }
    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AcceptCustomer(Guid id, CancellationToken cancellationToken)
    {
        if (!await CanAccessAsync("Approve", id, cancellationToken)) return Forbid();
        return await Mutation(requests.CommandAsync(new AcceptCustomerCommand(id), cancellationToken), cancellationToken);
    }
    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddToMyCustomer(Guid id, CancellationToken cancellationToken)
    {
        // Self-assignment is a separate privileged operation; without unrestricted
        // View it would become a route around Own/SelectedUsers ownership.
        if (!await documentAccess.HasCapabilityAsync("Customer", "AssignSelf", cancellationToken) ||
            (Enforce && !await HasPermissionAsync("View", cancellationToken)) ||
            !await CanAccessAsync("View", id, cancellationToken)) return Forbid();
        return await Mutation(requests.CommandAsync(new AddCustomerToCurrentUserCommand(id), cancellationToken), cancellationToken);
    }
    [Authorize, HttpPost]
    public async Task<IActionResult> CheckCus(Customer model, CancellationToken cancellationToken)
    {
        if (model is null) return BadRequest();
        if (!await documentAccess.HasViewAsync("Customer", cancellationToken) ||
            (Enforce && !await documentAccess.HasCapabilityAsync("Customer", "Create", cancellationToken) &&
                        !await documentAccess.HasCapabilityAsync("Customer", "Edit", cancellationToken)))
            return Forbid();
        var exists = await requests.QueryAsync(new CheckCustomerRegistrationQuery(model), cancellationToken);
        return exists.HasValue ? Ok(new { Status = exists.Value ? 500 : 200, error = exists.Value ? "مشتری قبلا در سیستم ثبت شده است" : "" }) : Ok();
    }
    [Authorize, HttpPost]
    public async Task<IActionResult> CheckDuplicate([FromBody] Customer model, CancellationToken cancellationToken)
    {
        if (model == null) return BadRequest();
        if (!await documentAccess.HasViewAsync("Customer", cancellationToken) ||
            (Enforce && !await documentAccess.HasCapabilityAsync("Customer", "Create", cancellationToken) &&
                        !await documentAccess.HasCapabilityAsync("Customer", "Edit", cancellationToken))) return Forbid();
        var data = await requests.QueryAsync(new FindDuplicateCustomersQuery(model), cancellationToken);
        return data.Count == 0 ? Ok(null) : PartialView("DuplicatePartial", data);
    }
    [Authorize, HttpPost]
    public async Task<IActionResult> UpCustomer([FromBody] Customer model, CancellationToken cancellationToken)
    {
        if (model is null || model.Id == Guid.Empty) return BadRequest();
        if (!await CanAccessAsync("Edit", model.Id, cancellationToken)) return Forbid();
        return await Mutation(requests.CommandAsync(new UpdateCustomerCommand(model), cancellationToken), cancellationToken);
    }
    [Authorize, HttpPost]
    public async Task<IActionResult> AddCustomer([FromBody] Customer model, CancellationToken cancellationToken)
    {
        if (model is null) return BadRequest();
        if (!await documentAccess.HasCapabilityAsync("Customer", "Create", cancellationToken)) return Forbid();
        return await Mutation(requests.CommandAsync(new CreateCustomerCommand(model), cancellationToken), cancellationToken);
    }
    [Authorize, HttpPost]
    public async Task<IActionResult> GetAllCustomerJuridical(CancellationToken cancellationToken)
    {
        if (!await documentAccess.HasViewAsync("Customer", cancellationToken)) return Forbid();
        var request = await ReadTableAsync(cancellationToken);
        return Ok(await requests.QueryAsync(new GetJuridicalCustomerTableQuery(request), cancellationToken));
    }
    [Authorize, HttpPost]
    public async Task<IActionResult> GetAllCustomerNonJuridical(CancellationToken cancellationToken)
    {
        if (!await documentAccess.HasViewAsync("Customer", cancellationToken)) return Forbid();
        var request = await ReadTableAsync(cancellationToken);
        return Ok(await requests.QueryAsync(new GetIndividualCustomerTableQuery(request), cancellationToken));
    }
    [Authorize]
    public async Task<IActionResult> GetAllCustomerPartial(int skip = 0, int take = 10, int roleType = -1, int juridical = -1, CancellationToken cancellationToken = default)
    {
        if (!await documentAccess.HasViewAsync("Customer", cancellationToken)) return Forbid();
        var result = await requests.QueryAsync(new GetCustomerCardsQuery(skip, take, roleType, juridical), cancellationToken);
        await PrepareCustomerCardPermissionsAsync(result.Customers, cancellationToken);
        return PartialView("GetAllCustomerPartial", result.Customers);
    }
    [NonAction]
    public async Task<string> GetUsersRel(IList<UserCustomer> userCustomers, CancellationToken cancellationToken) =>
        await requests.QueryAsync(new GetCustomerUserNamesQuery(userCustomers.Select(u => u.UserId).ToList()), cancellationToken);
    [NonAction]
    public async Task<IActionResult> NormalizeAllCustomers(CancellationToken cancellationToken)
    {
        await requests.CommandAsync(new NormalizeCustomersCommand(), cancellationToken);
        return Ok();
    }
    [Authorize]
    public async Task<IActionResult> SearchAllCustomerPartial(string val, int roleType = -1, int juridical = -1, CancellationToken cancellationToken = default)
    {
        if (!await documentAccess.HasViewAsync("Customer", cancellationToken)) return Forbid();
        var result = await requests.QueryAsync(new SearchCustomerCardsQuery(val, roleType, juridical), cancellationToken);
        await PrepareCustomerCardPermissionsAsync(result.Customers, cancellationToken);
        return PartialView("GetAllCustomerPartial", result.Customers);
    }
    [Authorize]
    public async Task<IActionResult> GetCustomersList(CancellationToken cancellationToken)
    {
        if (!await documentAccess.HasViewAsync("Customer", cancellationToken)) return Forbid();
        return Ok(await requests.QueryAsync(new GetCustomerSummariesQuery(), cancellationToken));
    }
    [Authorize]
    public async Task<IActionResult> GetCustomer(Guid id, CancellationToken cancellationToken)
    {
        if (!await CanAccessAsync("View", id, cancellationToken)) return Forbid();
        return Ok(await requests.QueryAsync(new GetCustomerQuery(id), cancellationToken));
    }
    [Authorize]
    public async Task<IActionResult> GetCustomerByMobile(string mobile, CancellationToken cancellationToken)
    {
        if (!await documentAccess.HasViewAsync("Customer", cancellationToken)) return Forbid();
        var person = await requests.QueryAsync(new GetCustomerByMobileQuery(mobile), cancellationToken);
        if (person is null) return Enforce ? NotFound() : Ok(null);
        return await CanAccessAsync("View", person.Id, cancellationToken) ? Ok(person) : Forbid();
    }
    [Authorize, HttpGet]
    public async Task<IActionResult> GetCustomerSelRelation(Guid id, CancellationToken cancellationToken)
    {
        if (!await CanAccessAsync("View", id, cancellationToken)) return Forbid();
        return Ok(await requests.QueryAsync(new GetCustomerExpertsQuery(id), cancellationToken));
    }
    [HttpGet]
    public async Task<IActionResult> GetSepidarFactors(int pfSerialNumber, int passType = 1, CancellationToken cancellationToken = default)
    {
        if (!await documentAccess.CanViewExternalInvoicesAsync(cancellationToken)) return Forbid();
        try
        {
            var result = await requests.QueryAsync(new GetCustomerSepidarInvoicesQuery(pfSerialNumber, passType), cancellationToken);
            return result.Status == 204 ? NoContent() : Ok(new { count = result.Count, html = result.Html });
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested) { return BadRequest(); }
    }
    [HttpGet]
    public async Task<IActionResult> GetAllPreFactorPartial(Guid customerId, bool showDeleted = false, CancellationToken cancellationToken = default)
    {
        if (!ModelState.IsValid || customerId == Guid.Empty) return BadRequest();
        try
        {
            var result = await requests.QueryAsync(
                new GetRelatedPreFactorsQuery(customerId, PreFactorListSource.CustomerProfile, showDeleted), cancellationToken);
            return result.Status == 200 ? Ok(new { count = result.Count, html = result.Html }) : StatusCode(result.Status);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested) { return BadRequest(); }
    }
    [HttpGet]
    public async Task<IActionResult> GetUsersForPreFactor(Guid cusId, Guid pfId, CancellationToken cancellationToken)
    {
        if (!await documentAccess.CanReassignPreFactorExpertsAsync(pfId, cancellationToken)) return Forbid();
        var pf = await customers.GetPreFactorAsync(pfId, cancellationToken);
        if (pf == null) return NotFound();
        if (cusId != Guid.Empty && cusId != pf.CustomerId) return Forbid();
        var result = await requests.QueryAsync(new GetPreFactorUsersQuery(pf.CustomerId ?? Guid.Empty, pfId), cancellationToken);
        return result == null ? NotFound("رکوردی یافت نشد!") : Ok(result);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeUsersPreFactor(Guid pfId, Guid? userId, Guid? taminUserId, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return BadRequest();
        if (!await documentAccess.CanReassignPreFactorExpertsAsync(pfId, cancellationToken)) return Forbid();
        return await Mutation(requests.CommandAsync(new ChangePreFactorUsersCommand(pfId, userId, taminUserId), cancellationToken), cancellationToken);
    }
    [Authorize, HttpGet]
    public async Task<IActionResult> GetPhonebook(string search = "", CancellationToken cancellationToken = default)
    {
        if (!await documentAccess.HasViewAsync("Customer", cancellationToken)) return Forbid();
        return Ok(await requests.QueryAsync(new GetCustomerPhonebookQuery(search), cancellationToken));
    }

    private async Task PrepareCustomerCardPermissionsAsync(IEnumerable<Customer> people, CancellationToken ct)
    {
        var ids = people.Select(customer => customer.Id).ToArray();
        ViewBag.EditableCustomers = await documentAccess.AllowedIdsAsync("Customer", "Edit", ids, ct);
        ViewBag.DeletableCustomers = await customers.GetDeletableIdsAsync(ids, ct);
        ViewBag.ApprovableCustomers = await documentAccess.AllowedIdsAsync("Customer", "Approve", ids, ct);
        ViewBag.ManageableCustomers = await documentAccess.AllowedIdsAsync("Customer", "ManageExperts", ids, ct);
        ViewBag.CanCreateReport = await documentAccess.HasViewAsync("Report", ct) &&
            await documentAccess.HasAsync("Report", "Create", ct);
    }

    private async Task<IActionResult> Mutation(Task<CustomerMutationResult> operation, CancellationToken cancellationToken)
    {
        try
        {
            var result = await operation;
            if (result.Status == 403) return Forbid();
            return result.Status == 200 && result.Value == null ? Ok() : StatusCode(result.Status, result.Value);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested) { return BadRequest(); }
    }
    private async Task<CustomerTableRequest> ReadTableAsync(CancellationToken cancellationToken)
    {
        var form = await Request.ReadFormAsync(cancellationToken);
        var sort = form["order[0][column]"].FirstOrDefault();
        return new(form["draw"].FirstOrDefault(), int.TryParse(form["start"], out var start) ? start : 0,
            int.TryParse(form["length"], out var length) ? length : 0, form[$"columns[{sort}][name]"].FirstOrDefault(),
            form["order[0][dir]"] == "asc", form["search[value]"].FirstOrDefault(), 0);
    }
}
