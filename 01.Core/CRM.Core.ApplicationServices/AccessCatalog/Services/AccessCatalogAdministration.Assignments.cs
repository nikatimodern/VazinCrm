using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.AccessCatalog.Repositories;

namespace CRM.Core.ApplicationServices.AccessCatalog.Services;

public sealed partial class AccessCatalogAdministration
{
    public Task<PermissionRulesEditor?> PermissionRulesAsync(Guid id, CancellationToken ct) => repository.PermissionRulesAsync(id, ct);

    public async Task<PermissionRulesWriteResult> SavePermissionRulesAsync(PermissionRulesDraft? draft, CancellationToken ct)
    {
        if (!await CRM.Core.ApplicationServices.Security.AdministrationAccess.HasAsync(access, "ManageAccess", ct))
            return new(new(false, Forbidden: true));
        if (draft == null || draft.PermissionId == Guid.Empty || draft.ExpectedRevision?.Length != 64)
            return new(new(false, Error: "درخواست تغییر قواعد مجوز معتبر نیست."));
        return await repository.SavePermissionRulesAsync(draft, ct);
    }

    public Task<PermissionAssignments?> PermissionAssignmentsAsync(Guid id, string? search, string? filter, int page, CancellationToken ct)
    {
        var term = search?.Trim();
        if (term?.Length > 150) term = term[..150];
        return repository.PermissionAssignmentsAsync(id, term, filter is "all" or "direct" or "denied" or "none" or "own" or "allScope" or "selected" or "excluded" ? filter : "holders",
            Math.Clamp(page, 1, 100000), ct);
    }

    public async Task<AccessCatalogResult> SavePermissionGrantAsync(PermissionGrantDraft? draft, CancellationToken ct)
    {
        if (!await CRM.Core.ApplicationServices.Security.AdministrationAccess.HasAsync(access, "ManageAccess", ct))
            return new(403, "مجوز این عملیات مدیریتی را ندارید.");
        if (draft == null || draft.PermissionId == Guid.Empty || draft.TargetType is not ("role" or "user") ||
            string.IsNullOrWhiteSpace(draft.TargetId) || draft.TargetId.Length > 450 ||
            string.IsNullOrWhiteSpace(draft.ExpectedRevision) || draft.ExpectedRevision.Length != 64)
            return new(400, "درخواست تغییر مجوز معتبر نیست. فهرست را دوباره دریافت کنید.");
        var permission = await repository.FindPermissionAsync(draft.PermissionId, ct);
        if (permission == null) return new(404, "دسترسی پیدا نشد.");
        var entity = await repository.FindEntityAsync(permission.AccessEntityId, ct);
        if (entity == null) return new(404, "انتیتی پیدا نشد.");
        var selected = draft.SelectedUserIds ?? [];
        if (selected.Length > 100 || selected.Distinct(StringComparer.OrdinalIgnoreCase).Count() != selected.Length)
            return new(400, "کاربران محدوده تکراری یا بیش از حد مجاز هستند.");
        if (draft.TargetType == "role")
        {
            if (draft.Scope != 0 && !AccessScopes.IsGrant(draft.Scope) || selected.Length != 0)
                return new(400, "نقش فقط می‌تواند مجوز اطلاعات خود یا همهٔ اطلاعات را داشته باشد.");
        }
        else
        {
            if (draft.IsAllowed == true && !AccessScopes.IsOverrideGrant(draft.Scope) ||
                draft.IsAllowed != true && draft.Scope != 0)
                return new(400, "وضعیت یا محدودهٔ مجوز شخصی معتبر نیست.");
            var scoped = draft.IsAllowed == true && draft.Scope is AccessScopes.SelectedUsers or AccessScopes.AllExceptSelectedUsers;
            if (scoped && (!AccessScopes.SupportsSelectedOwners(entity.Key) || !await repository.ValidateScopeUsersAsync(draft.TargetId, selected, ct)) ||
                !scoped && selected.Length != 0)
                return new(400, "برای این محدوده، کاربران معتبر و متفاوت از خود کاربر انتخاب کنید.");
        }
        if (draft.Scope > 0 && ((!permission.IsActive || !entity.IsActive) ||
            draft.Scope != AccessScopes.All && !permission.SupportsScope))
            return new(400, "دسترسی غیرفعال است یا محدودهٔ انتخابی را پشتیبانی نمی‌کند.");
        var result = await repository.SavePermissionGrantAsync(draft, ct);
        if (result.Forbidden) return new(403, "مجوز این عملیات مدیریتی را ندارید.");
        return result.Success ? new(200) : result.NotFound ? new(404, "نقش، کاربر یا دسترسی پیدا نشد.") :
            result.Conflict ? new(409, "این مجوز هم‌زمان تغییر کرده است؛ فهرست را تازه‌سازی و دوباره بررسی کنید.") :
            new(400, result.Error ?? "تغییر مجوز انجام نشد.");
    }
}
