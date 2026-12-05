#nullable enable
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Policies;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Infrastructures.Sql.AccessCatalog.Policies;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.AccessCatalog;

public sealed partial class AccessCatalogRepository
{
    private sealed record RuleRow(Guid Id, string Entity, string Action, bool Active, string? Settings, bool GrantToAllAccounts)
    {
        public PermissionKey Key => new(Entity, Action);
    }

    private Task<RuleRow[]> ReadRuleRowsAsync(CancellationToken ct) => db.AccessPermissions.AsNoTracking().OrderBy(row => row.Id)
        .Select(row => new RuleRow(row.Id, row.AccessEntity.Key, row.Key,
            row.IsActive && row.AccessEntity.IsActive, row.RuleSettings, row.GrantToAllAccounts)).ToArrayAsync(ct);

    private static string RuleRevision(RuleRow[] rows) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(rows)));

    private EntityPolicyRegistry RuleRegistry(PermissionRuleCatalog catalog) =>
        new(new AccessPolicyContext(actor, scopes, crm), new SalesDocumentAccess(scopes), catalog);

    private static Dictionary<PermissionKey, string> StoredRules(IEnumerable<RuleRow> rows) => rows
        .Where(row => row.Active && row.Settings != null).ToDictionary(row => row.Key, row => row.Settings!);

    private bool ValidRuleRows(RuleRow[] rows)
    {
        var stored = StoredRules(rows);
        if (stored.Count == 0) return true;
        var activeKeys = rows.Where(row => row.Active).Select(row => row.Key).ToHashSet();
        var catalog = PermissionRuleCatalog.BuiltIn;
        return stored.All(pair => PermissionRuleStorage.Read(pair.Value) is { } settings &&
                catalog.ValidDefaults(pair.Key, settings.DefaultGroups)) &&
            RuleRegistry(catalog.WithSettings(stored)).ValidatesRuleGraph(activeKeys, stored.Keys);
    }

    public async Task<PermissionRulesEditor?> PermissionRulesAsync(Guid permissionId, CancellationToken ct)
    {
        var rows = await ReadRuleRowsAsync(ct);
        var row = rows.SingleOrDefault(item => item.Id == permissionId && item.Active);
        if (row == null) return null;
        var catalog = PermissionRuleCatalog.BuiltIn;
        var registry = RuleRegistry(catalog);
        if (!registry.AcceptsRule(row.Key)) return null;
        var settings = row.Settings == null ? null : PermissionRuleStorage.Read(row.Settings);
        var builtIn = catalog.Find(row.Key);
        var (impact, _) = await RuleImpactAsync(row.Key, rows, ct);
        return new(RuleRevision(rows), settings, builtIn?.DefaultGroups ?? [], builtIn?.Dependencies ?? [],
            registry.DependencyChoices(row.Key, rows.Where(item => item.Active).Select(item => item.Key)), impact,
            row.Settings != null && settings == null);
    }

    public async Task<PermissionRulesWriteResult> SavePermissionRulesAsync(PermissionRulesDraft draft, CancellationToken ct)
    {
        if (draft.Settings != null && !PermissionRuleStorage.IsWellFormed(draft.Settings))
            return new(new(false, Error: "ساختار قواعد مجوز معتبر نیست."));
        var stored = PermissionRuleStorage.Write(draft.Settings);
        if (stored?.Length > PermissionRuleStorage.MaxLength)
            return new(new(false, Error: "اندازه قواعد مجوز بیش از حد مجاز است."));

        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            if (!await CanManageAccessInTransactionAsync(ct)) return new PermissionRulesWriteResult(new(false, Forbidden: true));
            var before = await ReadRuleRowsAsync(ct);
            if (RuleRevision(before) != draft.ExpectedRevision) return new PermissionRulesWriteResult(new(false, Conflict: true));
            var row = before.SingleOrDefault(item => item.Id == draft.PermissionId && item.Active);
            if (row == null) return new PermissionRulesWriteResult(new(false, NotFound: true));
            var catalog = PermissionRuleCatalog.BuiltIn;
            if (!RuleRegistry(catalog).AcceptsRule(row.Key) || !catalog.ValidDefaults(row.Key, draft.Settings?.DefaultGroups) ||
                draft.Settings is { } settings && settings.Dependencies.Count != settings.Dependencies.Distinct().Count())
                return new PermissionRulesWriteResult(new(false, Error: "شرایط پیش‌فرض یا وابستگی‌ها معتبر نیستند."));
            if (row.Settings == stored) return new PermissionRulesWriteResult(new(true), []);
            var after = before.Select(item => item.Id == row.Id ? item with { Settings = stored } : item).ToArray();
            if (!ValidRuleRows(after))
                return new PermissionRulesWriteResult(new(false, Error: "گراف وابستگی چرخه، مجوز غیرفعال یا رابطهٔ نامعتبر دارد."));

            var (_, recipients) = await RuleImpactAsync(row.Key, after, ct);
            var permission = await db.AccessPermissions.SingleAsync(item => item.Id == row.Id, ct);
            var eventId = await history.BeginAsync("SavePermissionRules", actor.UserId, ct);
            permission.RuleSettings = stored;
            await db.SaveChangesAsync(ct);
            if (!await CanManageAccessInTransactionAsync(ct))
                return new PermissionRulesWriteResult(new(false, Error: "این تغییر دسترسی مدیریت حساب فعلی را حذف می‌کند."));
            await history.FinishAsync(eventId, succeeded: true, ct);
            await tx.CommitAsync(ct);
            return new PermissionRulesWriteResult(new(true), recipients);
        });
    }

    private async Task<(PermissionRuleImpact Impact, string[] Recipients)> RuleImpactAsync(PermissionKey changed, RuleRow[] rows, CancellationToken ct)
    {
        var catalog = PermissionRuleCatalog.BuiltIn.WithSettings(StoredRules(rows));
        var registry = RuleRegistry(catalog);
        var reverse = new Dictionary<PermissionKey, List<RuleRow>>();
        foreach (var row in rows.Where(row => row.Active))
        {
            var inputs = (catalog.Find(row.Key)?.Dependencies.Select(edge => edge.Target) ?? []).Concat(registry.RelatedViews(row.Key));
            if (registry.InheritsView(row.Key)) inputs = inputs.Append(new(row.Entity, "View"));
            foreach (var input in inputs.Distinct())
            {
                if (!reverse.TryGetValue(input, out var dependents)) reverse[input] = dependents = [];
                dependents.Add(row);
            }
        }
        var affected = new HashSet<PermissionKey> { changed };
        var pending = new Queue<PermissionKey>();
        pending.Enqueue(changed);
        while (pending.TryDequeue(out var key))
            if (reverse.TryGetValue(key, out var dependents))
                foreach (var dependent in dependents)
                    if (affected.Add(dependent.Key)) pending.Enqueue(dependent.Key);

        var ids = rows.Where(row => row.Active && affected.Contains(row.Key)).Select(row => row.Id).ToArray();
        var roles = db.AccessRolePermissions.AsNoTracking().Where(grant => ids.Contains(grant.AccessPermissionId));
        var users = db.AccessUserPermissions.AsNoTracking().Where(grant => ids.Contains(grant.AccessPermissionId) && grant.IsAllowed);
        var members = from role in roles join membership in db.UserRoles on role.RoleId equals membership.RoleId select membership.UserId;
        var recipients = rows.Any(row => row.Active && row.GrantToAllAccounts && affected.Contains(row.Key))
            ? await db.Users.AsNoTracking().Select(user => user.Id).ToArrayAsync(ct)
            : await members.Union(users.Select(grant => grant.UserId)).ToArrayAsync(ct);
        return (new(recipients.Length, await roles.CountAsync(ct), await users.CountAsync(ct),
            affected.Select(key => key.ToString()).Order(StringComparer.Ordinal).ToArray()), recipients);
    }
}
