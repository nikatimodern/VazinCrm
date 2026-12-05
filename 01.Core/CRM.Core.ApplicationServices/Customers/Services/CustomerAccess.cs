using CRM.Core.ApplicationServices.Accounts.Abstractions;
using CRM.Core.Domain.AppUsers.Entities;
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
    IDocumentAccess documents)
{
    public bool ScopeEnforced => true;

    public Task<bool> HasAsync(string permission, CancellationToken ct) => documents.HasAsync("Customer", permission, ct);

    public Task<bool> HasCapabilityAsync(string permission, CancellationToken ct) =>
        documents.HasCapabilityAsync("Customer", permission, ct);

    public Task<bool> CanCreateAsync(Customer customer, CancellationToken ct) =>
        documents.CanCreateAsync(customer, ct);

    public Task<bool> IsWriteAuthorityCurrentAsync(CancellationToken ct) =>
        documents.IsWriteAuthorityCurrentAsync(ct);

    public Task<bool> CanAccessAsync(CustomerIdentity identity, string permission, Guid customerId, CancellationToken ct) =>
        documents.CanCustomerAsync(customerId, permission, ct);

    public Task<bool> CanAccessAllAsync(CustomerIdentity identity, string permission, CancellationToken ct) =>
        HasAsync(permission, ct);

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
