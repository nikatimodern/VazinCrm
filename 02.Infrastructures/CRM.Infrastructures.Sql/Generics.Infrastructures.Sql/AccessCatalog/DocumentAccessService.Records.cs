#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.AccessCatalog.Policies;
using CRM.Infrastructures.Sql.AccessCatalog.Policies;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Customers.Entities;
using CRM.Core.Domain.Deals.Entities;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.Factors.Entities;
using CRM.Framework.Domain;
using CRM.Infrastructures.Sql.Accountancies.QueryExtensions;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.AccessCatalog;

public sealed partial class DocumentAccessService
{
    public Task<IQueryable<T>> ApplyAsync<T>(IQueryable<T> query, string action, CancellationToken ct) where T : BaseEntity =>
        policies.ApplyAsync(query, action, ct);
    public async Task<IQueryable<T>> ApplyPreFactorRelatedViewAsync<T>(IQueryable<T> query, CancellationToken ct) where T : BaseEntity
    {
        // Only audited relationships can replace the child owner scope. Do not accept client-supplied link expressions.
        if (typeof(T) == typeof(Accountancy))
        {
            var rows = ((IQueryable<Accountancy>)query).ForPreFactor();
            var visible = (await policies.ApplyLinkedViewAsync(rows, PreFactorsForRelatedRead(), row => row.pfid, ct)).Select(row => row.Id);
            foreach (var permission in AccountancyViewAccessRules.Permissions)
            {
                if (!await policies.HasAnyAsync("Accountancy", permission.Action, ct)) continue;
                var method = permission.PayType;
                var exact = await policies.ApplyLinkedViewAsync(rows.Where(row => row.PayType == method),
                    PreFactorsForRelatedRead(), row => row.pfid, ct, permission.Action);
                visible = visible.Union(exact.Select(row => row.Id));
            }
            return (IQueryable<T>)rows.Where(row => visible.Contains(row.Id));
        }

        if (typeof(T) == typeof(CRM.Core.Domain.Supplies.Entities.Supply))
        {
            var rows = (IQueryable<CRM.Core.Domain.Supplies.Entities.Supply>)query;
            return (IQueryable<T>)await policies.ApplyLinkedViewAsync(rows, PreFactorsForRelatedRead(), row => (Guid?)row.PfId, ct);
        }

        if (typeof(T) == typeof(CRM.Core.Domain.Orders.Entities.OrderHead))
        {
            var rows = ((IQueryable<CRM.Core.Domain.Orders.Entities.OrderHead>)query).Where(row => !row.IsDeleted);
            return (IQueryable<T>)await policies.ApplyLinkedViewAsync(rows, PreFactorsForRelatedRead(), row => row.Prefactor, ct);
        }

        return query.Where(row => false);
    }

    public async Task<IQueryable<PreFactor>> ApplyOrderCreationPreFactorsAsync(IQueryable<PreFactor> rows, CancellationToken ct)
    {
        var visible = await policies.ApplyAsync(rows.Where(row => !row.IsDeleted), "View", ct);
        var owners = await policies.DestinationOwnersAsync("OrderHead", "Create", ct);
        var permitted = visible.Where(row => false);
        foreach (var owner in owners)
            permitted = permitted.Union(visible.Where(DocumentOwnerAccessRules.For<PreFactor>(owner)));
        return permitted;
    }

    public async Task<IReadOnlySet<Guid>> OrderCreatablePreFactorIdsAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var allowed = new HashSet<Guid>();
        foreach (var page in ids.Where(id => id != Guid.Empty).Distinct().Chunk(1000))
        {
            var rows = await ApplyOrderCreationPreFactorsAsync(
                db.PreFactors.AsNoTracking().Where(row => page.Contains(row.Id)), ct);
            allowed.UnionWith(await rows.Select(row => row.Id).ToListAsync(ct));
        }
        return allowed;
    }

    private IQueryable<PreFactor> PreFactorsForRelatedRead() => db.PreFactors.Where(row => !row.IsDeleted);

    public Task<bool> AllowsRowAsync<T>(T row, string action, CancellationToken ct) where T : BaseEntity =>
        policies.AllowsAsync(row, action, ct);
    public Task<IReadOnlySet<Guid>> AllowedIdsAsync(string entity, string action, IEnumerable<Guid> ids, CancellationToken ct) =>
        policies.AllowedIdsAsync(entity, action, ids, ct);
    public Task<IReadOnlySet<Guid>> AllowedMaterializedIdsAsync<T>(IReadOnlyList<T> rows, string action, CancellationToken ct) where T : BaseEntity =>
        policies.AllowedMaterializedIdsAsync(rows, action, ct);
    public async Task<IReadOnlySet<string>> AllowedRecipientsAsync(IEnumerable<string> candidates, IReadOnlyList<RecordAccessTarget> sources, CancellationToken ct)
    {
        var allowed = new HashSet<string>(StringComparer.Ordinal);
        if (sources.Count == 0) return allowed;
        var ids = candidates.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToArray();
        // Reuse the per-operation grant loader. Each registry resolves record rules for exactly one recipient.
        await scopes.PreloadAsync(ids, ct);
        foreach (var id in ids)
        {
            var recipient = RecipientPolicies(id);
            var canRead = true;
            foreach (var source in sources)
            {
                canRead = source.RecordId is Guid recordId
                    ? await recipient.CanAsync(source.Entity, "View", recordId, ct)
                    : await recipient.HasViewAsync(source.Entity, ct);
                if (!canRead) break;
            }
            if (canRead) allowed.Add(id);
        }
        return allowed;
    }
    public async Task<IReadOnlySet<(string UserId, Guid RecordId)>> AllowedRecipientRecordsAsync(string entity,
        IEnumerable<(string UserId, Guid RecordId)> candidates, CancellationToken ct)
    {
        var groups = candidates.Where(target => !string.IsNullOrWhiteSpace(target.UserId) && target.RecordId != Guid.Empty)
            .GroupBy(target => target.UserId, StringComparer.Ordinal).ToArray();
        await scopes.PreloadAsync(groups.Select(group => group.Key), ct);
        var allowed = new HashSet<(string UserId, Guid RecordId)>();
        foreach (var group in groups)
        {
            var visible = await RecipientPolicies(group.Key).AllowedIdsAsync(entity, "View", group.Select(item => item.RecordId), ct);
            foreach (var id in visible) allowed.Add((group.Key, id));
        }

        return allowed;
    }

    public Task<bool> CanRecipientViewProposedAsync<T>(string userId, T row, CancellationToken ct) where T : BaseEntity =>
        !string.IsNullOrWhiteSpace(userId) ? RecipientPolicies(userId).AllowsProposedAsync(row, "View", ct) : Task.FromResult(false);

    private EntityPolicyRegistry RecipientPolicies(string userId) =>
        new(new AccessPolicyContext(new Recipient(userId), scopes, db), salesDocuments);

    private sealed record Recipient(string UserId) : IAccessSubject
    {
        public bool IsAuthenticated => true;
    }

    public Task<bool> CanCreateAsync<T>(T proposed, CancellationToken ct) where T : BaseEntity =>
        CanAccessProposedAsync(proposed, "Create", ct);

    public Task<bool> CanAccessProposedAsync<T>(T proposed, string action, CancellationToken ct) where T : BaseEntity =>
        policies.AllowsProposedAsync(proposed, action, ct);

    public async Task<bool> IsWriteAuthorityCurrentAsync(CancellationToken ct)
    {
        if (!subject.IsAuthenticated || string.IsNullOrWhiteSpace(UserId)) return false;
        // Establish a baseline for callers that did not need a catalog lookup earlier.
        await scopes.GetSnapshotAsync(UserId, ct);
        return await scopes.IsSnapshotCurrentAsync(UserId, ct);
    }

    public Task<bool> CanAsync(string entity, string action, Guid id, CancellationToken ct) =>
        policies.CanAsync(entity, action, id, ct);
    public Task<IQueryable<Customer>> CustomersAsync(IQueryable<Customer> query, string action, CancellationToken ct) => ApplyAsync(query, action, ct);
    public Task<IQueryable<Deal>> DealsAsync(IQueryable<Deal> query, string action, CancellationToken ct) => ApplyAsync(query, action, ct);
    public Task<IQueryable<PreFactor>> PreFactorsAsync(IQueryable<PreFactor> query, string action, CancellationToken ct) => ApplyAsync(query, action, ct);
    public Task<IQueryable<Factor>> FactorsAsync(IQueryable<Factor> query, string action, CancellationToken ct) => ApplyAsync(query, action, ct);
    public Task<bool> CanCustomerAsync(Guid id, string action, CancellationToken ct) => CanAsync(nameof(Customer), action, id, ct);
    public Task<bool> CanDealAsync(Guid id, string action, CancellationToken ct) => CanAsync(nameof(Deal), action, id, ct);
    public Task<bool> AllowsPreFactorAsync(PreFactor row, string action, CancellationToken ct) => AllowsRowAsync(row, action, ct);
    public Task<bool> AllowsFactorAsync(Factor row, string action, CancellationToken ct) => AllowsRowAsync(row, action, ct);
}
