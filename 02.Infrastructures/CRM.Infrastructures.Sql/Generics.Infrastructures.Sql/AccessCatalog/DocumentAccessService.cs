#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Infrastructures.Sql.AccessCatalog.Policies;
using Generics.Infrastructures.Sql;

namespace CRM.Infrastructures.Sql.AccessCatalog;

/// <summary>Single public entry point. Registered entity policies own permission and ownership decisions.</summary>
public sealed partial class DocumentAccessService : IDocumentAccess
{
    private readonly IAccessSubject subject;
    private readonly IAccessScopeService scopes;
    private readonly CRMContextDb db;
    private readonly AccessPolicyContext context;
    private readonly EntityPolicyRegistry policies;

    public DocumentAccessService(IAccessSubject subject, IAccessScopeService scopes, CRMContextDb db,
        UserContextDb users, ISalesDocumentAccess salesDocuments)
    {
        this.subject = subject;
        this.scopes = scopes;
        this.db = db;
        context = new AccessPolicyContext(subject, scopes, db, users);
        policies = new EntityPolicyRegistry(context, salesDocuments);
    }
    private string UserId => subject.UserId;
    // Compatibility only: no rollout flag can restore role authority.
    public bool IsEnforced(string entity) => true;
    public Task<bool> HasAsync(string entity, string action, CancellationToken ct) => policies.HasAsync(entity, action, ct);
    public Task<bool> HasAnyAsync(string entity, string action, CancellationToken ct) => policies.HasAnyAsync(entity, action, ct);
    public Task<bool> HasViewAsync(string entity, CancellationToken ct) => policies.HasViewAsync(entity, ct);
    public Task<bool> HasCapabilityAsync(string entity, string action, CancellationToken ct) => policies.HasCapabilityAsync(entity, action, ct);
    private Task<DealOwnerAccess> OwnersAsync(string permission, CancellationToken ct) => policies.OwnersAsync(permission, ct);
}
