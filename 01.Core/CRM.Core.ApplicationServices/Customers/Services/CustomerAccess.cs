using CRM.Core.ApplicationServices.Accounts.Abstractions;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.AppUsers.Repositories;
using CRM.Core.Domain.Customers.Entities;
using CRM.Framework;
namespace CRM.Core.ApplicationServices.Customers.Services;

public sealed record CustomerIdentity(AppUser User, bool CanManage, bool CanReadDeleted)
{
    public bool IsCustomer => !User.IsEmployee && User.IsCustomer;
}
public sealed class CustomerAccess(
    IAccountUserRepository users, IAccountRequestContext context,
    IAccessScopeService scopeService, IDocumentAccess documents)
{
    public bool ScopeEnforced => true;

    public Task<byte> GetScopeAsync(CustomerIdentity identity, string permission, CancellationToken ct) =>
        scopeService.GetEffectiveScopeAsync(identity.User.Id, "Customer." + permission, ct);

    public Task<CustomerOwnerAccess> GetOwnerFilterAsync(CustomerIdentity identity, string permission, CancellationToken ct) =>
        scopeService.GetCustomerOwnerAccessAsync(identity.User.Id, "Customer." + permission, ct);

    public Task<bool> CanAccessAsync(CustomerIdentity identity, string permission, Guid customerId, CancellationToken ct) =>
        documents.CanCustomerAsync(customerId, permission, ct);

    public async Task<bool> CanAccessAllAsync(CustomerIdentity identity, string permission, CancellationToken ct) =>
        await GetScopeAsync(identity, permission, ct) == AccessScopes.All;

    public async Task<CustomerIdentity> GetAsync(CancellationToken ct)
    {
        var user = await users.FindByIdAsync(context.UserId, ct) ?? throw new UnauthorizedAccessException();
        var canManage = await documents.HasViewAsync("Customer", ct) && await documents.HasAsync("Customer", "ManageExperts", ct);
        var canReadDeleted = await documents.HasAsync("ASetting", "View", ct) && await documents.HasAsync("ASetting", "ViewRecycleBin", ct);
        return new(user, canManage, canReadDeleted);
    }
    public static void Stamp(Customer customer, AppUser user)
    { customer.UserModify = user.FullName; customer.UserModifyID = user.Id; customer.ModifyDate = DateTime.Now; customer.ModifyDateTxt = BaseServices.GetDateTimePersian(); }
}
