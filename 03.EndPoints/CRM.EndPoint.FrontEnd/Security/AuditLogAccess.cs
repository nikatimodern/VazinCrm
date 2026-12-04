using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.LogSystems.Entities;

namespace CRM.EndPoint.FrontEnd.Security;

/// <summary>Logs are projections of protected records, not a second way to read those records.</summary>
public static class AuditLogAccess
{
    public static async Task<bool> CanReadRecordAsync(DocumentAccessPolicy access, string entity, string id, CancellationToken ct)
    {
        if (!Guid.TryParse(id, out var key) || key == Guid.Empty) return false;
        return (await ReadableIdsAsync(access, entity, [key], ct)).Contains(key);
    }

    private static async Task<IReadOnlySet<Guid>> ReadableIdsAsync(DocumentAccessPolicy access, string entity, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var permitted = entity switch
        {
            "Customer" or "Deal" => await access.HasDashboardSourceViewAsync(entity, ct),
            "PreFactor" or "Factor" or "OrderHead" or "Supply" or "SupplyFactor" or "Accountancy" or
            "RequestAmount" or "Payment" or "BankAccount" or "Checkbook" or "Check" or "Transfer" or
            "Cashier" or "Cash" or "BaseCash" or "BaseCenterCash" or "CashGroup" or "Warehouse" or
            "WarehouseProduct" or "WarehouseTransaction" or "WarehouseVoucher" or "Contract" or
            "Carizo" or "Report" or "CallRecording" or "Contact" or "Agent" =>
                access.IsEnforced(entity),
            "AppUser" => await access.HasAsync("LogSystem", "ViewUserEvents", ct),
            _ => false
        };
        if (!permitted) return new HashSet<Guid>();
        return entity == "AppUser" ? ids.ToHashSet() : await access.AllowedIdsAsync(entity, "View", ids, ct);
    }

    public static async Task<List<LogSystem>> FilterAsync(DocumentAccessPolicy access, IEnumerable<LogSystem> logs, CancellationToken ct)
    {
        var rows = logs.ToList();
        var candidates = new Dictionary<string, HashSet<Guid>>(StringComparer.Ordinal);
        void Add(string entity, string value)
        {
            if (string.IsNullOrWhiteSpace(entity) || !Guid.TryParse(value, out var id) || id == Guid.Empty) return;
            if (!candidates.TryGetValue(entity, out var ids)) candidates.Add(entity, ids = []);
            ids.Add(id);
        }
        foreach (var log in rows)
        {
            Add(log.EntityName, log.EntityId);
            Add(log.ParentEntityName, log.ParentEntityId);
        }

        var allowed = new Dictionary<string, IReadOnlySet<Guid>>(StringComparer.Ordinal);
        foreach (var (entity, ids) in candidates)
            allowed[entity] = await ReadableIdsAsync(access, entity, ids, ct);

        bool Allows(string entity, string value) => entity != null && Guid.TryParse(value, out var id) &&
            allowed.TryGetValue(entity, out var ids) && ids.Contains(id);

        return rows.Where(log =>
        {
            var hasParent = !string.IsNullOrWhiteSpace(log.ParentEntityName) || !string.IsNullOrWhiteSpace(log.ParentEntityId);
            if (log.EntityName == "AppUser")
                return !hasParent && log.ActionType is (LogActionEnum.ثبت or LogActionEnum.ورود_کاربر or LogActionEnum.خروج_کاربر)
                    && Allows(log.EntityName, log.EntityId);
            if (hasParent && !Allows(log.ParentEntityName, log.ParentEntityId)) return false;
            return log.EntityName == "Attachment" && hasParent || Allows(log.EntityName, log.EntityId);
        }).ToList();
    }
}
