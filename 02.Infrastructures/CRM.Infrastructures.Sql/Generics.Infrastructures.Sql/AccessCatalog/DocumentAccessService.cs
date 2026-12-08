#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Infrastructures.Sql.AccessCatalog.Policies;

namespace CRM.Infrastructures.Sql.AccessCatalog;

/// <summary>Single public entry point. Registered entity policies own permission and ownership decisions.</summary>
public sealed partial class DocumentAccessService : IDocumentAccess
{
    private readonly IAccessSubject subject;
    private readonly IAccessScopeService scopes;
    private readonly CRMContextDb db;
    private readonly AccessPolicyContext context;
    private readonly EntityPolicyRegistry policies;
    private readonly ISalesDocumentAccess salesDocuments;

    public DocumentAccessService(IAccessSubject subject, IAccessScopeService scopes, CRMContextDb db,
        ISalesDocumentAccess salesDocuments)
    {
        this.subject = subject;
        this.scopes = scopes;
        this.db = db;
        this.salesDocuments = salesDocuments;
        context = new AccessPolicyContext(subject, scopes, db);
        policies = new EntityPolicyRegistry(context, salesDocuments);
    }
    private string UserId => context.UserId;
    // Compatibility only: no rollout flag can restore role authority.
    public bool IsEnforced(string entity) => true;
    public Task<bool> HasAsync(string entity, string action, CancellationToken ct) => policies.HasAsync(entity, action, ct);
    public Task<bool> HasAnyAsync(string entity, string action, CancellationToken ct) => policies.HasAnyAsync(entity, action, ct);
    public Task<bool> HasViewAsync(string entity, CancellationToken ct) => policies.HasViewAsync(entity, ct);
    public async Task<bool> CanViewAccountancyPaymentTypeAsync(CRM.Core.Domain.Accountancies.Enum.PayTypeEnum payType, CancellationToken ct)
    {
        foreach (var permission in CRM.Core.Domain.AccessCatalog.Policies.AccountancyViewAccessRules.Permissions)
            if (permission.PayType == payType)
                return await policies.HasGeneralAccountancyViewAsync(ct) ||
                    await policies.HasAnyAsync("Accountancy", permission.Action, ct);
        return false;
    }
    public Task<bool> HasCapabilityAsync(string entity, string action, CancellationToken ct) => policies.HasCapabilityAsync(entity, action, ct);
    private Task<DealOwnerAccess> OwnersAsync(string permission, CancellationToken ct) => policies.OwnersAsync(permission, ct);
}
