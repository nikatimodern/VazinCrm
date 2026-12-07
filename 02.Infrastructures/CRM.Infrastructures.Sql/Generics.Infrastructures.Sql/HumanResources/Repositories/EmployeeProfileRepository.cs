using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.HumanResources.Entities;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.Core.Domain.AppUsers.Repositories;
using CRM.Core.Domain.HumanResources.Repositories;
using Generics.Infrastructures.Sql;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CRM.Infrastructures.Sql.HumanResources.Repositories;

// Ordinary profile writes remain separate from the dedicated account-link workflow.
// Database uniqueness guards indexed identifiers; serializable profile writes
// also protect the optional birth certificate number business rule.
public sealed class EmployeeProfileRepository(CRMContextDb db, UserContextDb users, IAdminUserRepository adminUsers) : IEmployeeProfileRepository
{
    public async Task<EmployeeProfileDetail> GetAsync(Guid id, IReadOnlyCollection<Guid> allowedIds, CancellationToken ct)
    {
        if (allowedIds is null || !allowedIds.Contains(id)) return null;
        var row = await db.HrEmployeeProfiles.AsNoTracking().Where(x => x.Id == id && !x.IsDeleted)
            .Select(x => new { x.AppUserId, Detail = new EmployeeProfileDetail(x.Id, x.PersonnelCode, x.FirstName, x.LastName,
                x.AppUserId != null, EF.Property<byte[]>(x, "RowVersion"),
                new EmployeePersonalDetails(x.FatherName, x.NationalCode, x.BirthCertificateNumber, x.BirthDate, x.Mobile, x.Telephone, x.Email, x.Address, x.Education, x.EmergencyContactName, x.EmergencyContactPhone, x.Latitude, x.Longitude), x.EducationDocumentContent != null) }).SingleOrDefaultAsync(ct);
        if (row is null) return null;
        if (string.IsNullOrWhiteSpace(row.AppUserId)) return row.Detail;

        var account = await users.Users.AsNoTracking().Where(x => x.Id == row.AppUserId)
            .Select(x => new { x.Id, x.PersonImageUrl, x.FirstName, x.LastName, x.UserName, x.PositionTxt,
                HasPassword = x.PasswordHash != null && x.PasswordHash != "", x.LockoutEnd, x.IsEmployee }).SingleOrDefaultAsync(ct);
        return row.Detail with
        {
            PersonImageUrl = account?.PersonImageUrl,
            AccountDisplayName = account == null ? null : (account.FirstName + " " + account.LastName).Trim(),
            Account = account == null ? null : new HrLinkedAccount(account.Id, account.UserName,
                (account.FirstName + " " + account.LastName).Trim(), account.PositionTxt, account.HasPassword,
                !account.LockoutEnd.HasValue || account.LockoutEnd.Value <= DateTimeOffset.UtcNow, account.IsEmployee)
        };
    }

    public async Task<string> GetLinkedAccountIdAsync(Guid id, IReadOnlyCollection<Guid> allowedIds, CancellationToken ct)
    {
        if (allowedIds == null || !allowedIds.Contains(id)) return null;
        return await db.HrEmployeeProfiles.AsNoTracking().Where(x => x.Id == id && !x.IsDeleted)
            .Select(x => x.AppUserId).SingleOrDefaultAsync(ct);
    }

    public async Task<EmployeeEducationDocument> GetEducationDocumentAsync(Guid id, IReadOnlyCollection<Guid> allowedIds, CancellationToken ct)
    {
        if (allowedIds is null || !allowedIds.Contains(id)) return null;
        return await db.HrEmployeeProfiles.AsNoTracking()
            .Where(x => x.Id == id && !x.IsDeleted && x.EducationDocumentContent != null)
            .Select(x => new EmployeeEducationDocument(x.EducationDocumentContent, x.EducationDocumentType))
            .SingleOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<EmployeeAccountCandidate>> GetCandidatesAsync(IReadOnlyCollection<string> allowedAccountIds, CancellationToken ct, string search = null)
    {
        if (allowedAccountIds is null || allowedAccountIds.Count == 0) return Array.Empty<EmployeeAccountCandidate>();
        var ids = allowedAccountIds.Distinct().ToArray();
        var linked = await db.HrEmployeeProfiles.AsNoTracking().Where(x => x.AppUserId != null && ids.Contains(x.AppUserId))
            .Select(x => x.AppUserId).ToListAsync(ct);
        var query = users.Users.AsNoTracking().Where(x => x.IsEmployee && !x.OrganAdmin && ids.Contains(x.Id) && !linked.Contains(x.Id));
        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(x => x.UserName.Contains(search) || x.FirstName.Contains(search) ||
                x.LastName.Contains(search) || (x.FirstName + " " + x.LastName).Contains(search));
        return await query.OrderBy(x => x.LastName).ThenBy(x => x.FirstName).ThenBy(x => x.Id).Take(100)
            .Select(x => new EmployeeAccountCandidate(x.Id, x.FirstName, x.LastName) { UserName = x.UserName }).ToListAsync(ct);
    }

    public async Task<HrAccountChangeResult> ChangeAccountAsync(HrAccountChange change, string actorId,
        IReadOnlyCollection<Guid> allowedEmployeeIds, IReadOnlyCollection<string> allowedAccountIds, CancellationToken ct)
    {
        if (change == null || string.IsNullOrWhiteSpace(actorId) || !Enum.IsDefined(change.Operation) ||
            change.RowVersion?.Length != 8) return new(EmployeeSaveStatus.Invalid);
        if (!allowedEmployeeIds.Contains(change.EmployeeId)) return new(EmployeeSaveStatus.Denied);
        // Lock the profile before creating an Identity user, including competing create/link requests.
        // The two contexts have independent transactions; a newly created account is disabled
        // and has no roles, so a failed final CRM commit cannot leave an enabled orphan.
        var identityCommitAttempted = false;
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var profile = await db.HrEmployeeProfiles.FromSqlInterpolated(
                $"SELECT * FROM [HrEmployeeProfiles] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {change.EmployeeId}")
                .SingleOrDefaultAsync(x => !x.IsDeleted, ct);
            if (profile == null) return new(EmployeeSaveStatus.NotFound);
            var version = db.Entry(profile).Property<byte[]>("RowVersion");
            if (!version.CurrentValue.SequenceEqual(change.RowVersion))
                return new(EmployeeSaveStatus.Conflict, "پرونده تغییر کرده است. آن را دوباره باز کنید.");
            version.OriginalValue = change.RowVersion;

            if (change.Operation == HrAccountOperation.Unlink)
            {
                if (profile.AppUserId == null) return new(EmployeeSaveStatus.Conflict);
                if (profile.AppUserId == actorId || !allowedAccountIds.Contains(profile.AppUserId))
                    return new(EmployeeSaveStatus.Denied);
                profile.LinkAccount(null);
                StampAccountLink(profile, actorId);
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return new(EmployeeSaveStatus.Saved);
            }
            if (profile.AppUserId != null)
                return new(EmployeeSaveStatus.Conflict, "این پرونده از قبل حساب کاربری دارد.");

            if (change.Operation == HrAccountOperation.Link)
            {
                if (string.IsNullOrWhiteSpace(change.AccountId) || !allowedAccountIds.Contains(change.AccountId))
                    return new(EmployeeSaveStatus.Denied);
                if (!await users.Users.AsNoTracking().AnyAsync(x => x.Id == change.AccountId && x.IsEmployee && !x.OrganAdmin, ct))
                    return new(EmployeeSaveStatus.Invalid, "حساب پرسنلی انتخاب‌شده معتبر نیست.");
                if (await db.HrEmployeeProfiles.AnyAsync(x => x.AppUserId == change.AccountId, ct))
                    return new(EmployeeSaveStatus.Conflict, "این حساب به پرونده دیگری متصل است.");
                profile.LinkAccount(change.AccountId);
                StampAccountLink(profile, actorId);
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return new(EmployeeSaveStatus.Saved);
            }

            // Reuse the same Identity creation repository and password validators as Admin/Create.
            await using var identityTx = await users.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            var user = new AppUser
            {
                UserName = change.UserName.Trim(), FirstName = profile.FirstName, LastName = profile.LastName,
                PhoneNumber = change.PhoneNumber.Trim(), Email = change.Email.Trim(),
                IsEmployee = true, LockoutEnabled = true, LockoutEnd = DateTimeOffset.UtcNow.AddYears(300)
            };
            var created = await adminUsers.CreateAsync(user, change.Password, ct);
            if (!created.Succeeded)
                return new(EmployeeSaveStatus.Invalid, "ایجاد حساب ناموفق بود. نام کاربری، ایمیل و شرایط رمز عبور را بررسی کنید.");
            profile.LinkAccount(user.Id);
            StampAccountLink(profile, actorId);
            await db.SaveChangesAsync(ct);
            identityCommitAttempted = true;
            await identityTx.CommitAsync(ct);
            await tx.CommitAsync(ct);
            return new(EmployeeSaveStatus.Saved);
        }
        catch (Exception ex) when (identityCommitAttempted && ex is not OutOfMemoryException)
        {
            // Commit outcome may be uncertain. Never delete or recreate an account blindly.
            return new(EmployeeSaveStatus.Conflict, "نتیجه اتصال قطعی نیست. پرونده را دوباره باز کنید؛ اگر حساب غیرفعال ایجاد شده ولی متصل نیست، آن را از حساب‌های موجود انتخاب کنید.");
        }
        catch (DbUpdateConcurrencyException) { return new(EmployeeSaveStatus.Conflict); }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 or 1205 })
        { return new(EmployeeSaveStatus.Conflict, "حساب قبلاً تخصیص یافته یا اطلاعات هم‌زمان تغییر کرده است."); }
        catch (SqlException ex) when (ex.Number == 1205) { return new(EmployeeSaveStatus.Conflict); }
    }

    private static void StampAccountLink(EmployeeProfile profile, string actorId)
    {
        profile.UserModifyID = actorId;
        profile.ModifyDate = DateTime.Now;
        profile.ModifyDateTxt = CRM.Framework.BaseServices.GetDateTimePersian();
    }

    public async Task<EmployeeSaveResult> CreateAsync(CreateEmployeeProfileInput input, string actorId,
        IReadOnlyCollection<string> allowedAccountIds, CancellationToken ct)
    {
        if (input is null || string.IsNullOrWhiteSpace(actorId)) return new(EmployeeSaveStatus.Invalid);
        var accountId = string.IsNullOrWhiteSpace(input.AppUserId) ? null : input.AppUserId.Trim();
        var first = input.FirstName;
        var last = input.LastName;
        if (accountId != null)
        {
            if (allowedAccountIds is null || !allowedAccountIds.Contains(accountId)) return new(EmployeeSaveStatus.Denied);
            var account = await users.Users.AsNoTracking().Where(x => x.Id == accountId && x.IsEmployee)
                .Select(x => new { x.FirstName, x.LastName }).SingleOrDefaultAsync(ct);
            if (account is null) return new(EmployeeSaveStatus.Invalid);
            first = account.FirstName;
            last = account.LastName;
        }
        // Serialize allocation, including soft-deleted rows, and keep the existing unique index.
        // Numeric legacy codes are preserved; the next code starts at 1001 or above the maximum.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        EmployeeProfile entity;
        try
        {
            var maximum = (await db.Database.SqlQueryRaw<long>(
                "SELECT COALESCE(MAX(TRY_CONVERT(bigint, [PersonnelCode])), CONVERT(bigint, 1000)) AS [Value] FROM [HrEmployeeProfiles] WITH (UPDLOCK, HOLDLOCK)")
                .ToListAsync(ct)).Single();
            if (maximum == long.MaxValue) return Conflict(EmployeeConflictField.PersonnelCode);
            var code = (Math.Max(1000L, maximum) + 1).ToString(CultureInfo.InvariantCulture);
            entity = new EmployeeProfile(code, first, last, accountId);
            entity.SetPersonalDetails(input.PersonalDetails ?? new EmployeePersonalDetails());
            if (input.EducationDocument != null) entity.SetEducationDocument(input.EducationDocument);
        }
        catch (ArgumentException) { return new(EmployeeSaveStatus.Invalid); }
        catch (SqlException ex) when (ex.Number == 1205) { return Conflict(EmployeeConflictField.Retry); }
        entity.UserCreatorID = actorId;
        entity.UserModifyID = actorId;
        db.HrEmployeeProfiles.Add(entity);
        var result = await PersistAsync(entity, ct);
        if (result.Status == EmployeeSaveStatus.Saved)
            await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<EmployeeSaveResult> EditAsync(EditEmployeeProfileInput input, string actorId,
        IReadOnlyCollection<Guid> allowedIds, CancellationToken ct)
    {
        if (input is null || string.IsNullOrWhiteSpace(actorId) || input.RowVersion?.Length != 8)
            return new(EmployeeSaveStatus.Invalid);
        if (allowedIds is null || !allowedIds.Contains(input.Id)) return new(EmployeeSaveStatus.Denied);
        // Both create and edit must protect the duplicate check until commit,
        // including identifiers that do not yet have a database unique index.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var result = await EditWithinTransactionAsync(input, actorId, ct);
            if (result.Status == EmployeeSaveStatus.Saved)
                await transaction.CommitAsync(ct);
            return result;
        }
        catch (SqlException ex) when (ex.Number == 1205)
        {
            return Conflict(EmployeeConflictField.Retry);
        }
    }

    private async Task<EmployeeSaveResult> EditWithinTransactionAsync(EditEmployeeProfileInput input, string actorId, CancellationToken ct)
    {
        var entity = await db.HrEmployeeProfiles.SingleOrDefaultAsync(x => x.Id == input.Id && !x.IsDeleted, ct);
        if (entity is null) return new(EmployeeSaveStatus.NotFound);
        if (!db.Entry(entity).Property<byte[]>("RowVersion").CurrentValue.SequenceEqual(input.RowVersion))
            return Conflict(EmployeeConflictField.ConcurrentChange);
        try
        {
            entity.SetName(input.FirstName, input.LastName);
            entity.SetPersonalDetails(input.PersonalDetails ?? new EmployeePersonalDetails());
            if (input.EducationDocument != null) entity.SetEducationDocument(input.EducationDocument);
        }
        catch (ArgumentException)
        {
            db.Entry(entity).State = EntityState.Detached;
            return new(EmployeeSaveStatus.Invalid);
        }
        db.Entry(entity).Property<byte[]>("RowVersion").OriginalValue = input.RowVersion;
        entity.UserModifyID = actorId;
        entity.ModifyDate = DateTime.Now;
        entity.ModifyDateTxt = CRM.Framework.BaseServices.GetDateTimePersian();
        return await PersistAsync(entity, ct);
    }

    private async Task<EmployeeSaveResult> PersistAsync(EmployeeProfile entity, CancellationToken ct)
    {
        try
        {
            // Reserve identifiers on soft-deleted profiles as well.
            var conflict = await FindConflictAsync(entity, ct);
            if (conflict != null)
            {
                db.Entry(entity).State = EntityState.Detached;
                return conflict;
            }
            await db.SaveChangesAsync(ct);
            return new(EmployeeSaveStatus.Saved, entity.Id);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.Entry(entity).State = EntityState.Detached;
            return Conflict(EmployeeConflictField.ConcurrentChange);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 } sql)
        {
            db.Entry(entity).State = EntityState.Detached;
            // Do not return raw SQL messages or duplicate key values.
            var field = sql.Message.Contains("IX_HrEmployeeProfiles_NationalCode", StringComparison.OrdinalIgnoreCase)
                ? EmployeeConflictField.NationalCode
                : sql.Message.Contains("IX_HrEmployeeProfiles_AppUserId", StringComparison.OrdinalIgnoreCase)
                    ? EmployeeConflictField.Account
                    : sql.Message.Contains("IX_HrEmployeeProfiles_PersonnelCode", StringComparison.OrdinalIgnoreCase)
                        ? EmployeeConflictField.PersonnelCode : EmployeeConflictField.None;
            // Edits do not own an explicit transaction, so the committed conflicting
            // profile can be looked up after a concurrent insert wins the unique index.
            if (db.Database.CurrentTransaction == null)
                return await FindConflictAsync(entity, ct) ?? Conflict(field);
            return Conflict(field);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 1205 })
        {
            db.Entry(entity).State = EntityState.Detached;
            return Conflict(EmployeeConflictField.Retry);
        }
        catch (SqlException ex) when (ex.Number == 1205)
        {
            db.Entry(entity).State = EntityState.Detached;
            return Conflict(EmployeeConflictField.Retry);
        }
    }

    private async Task<EmployeeSaveResult> FindConflictAsync(EmployeeProfile entity, CancellationToken ct)
    {
        var others = db.HrEmployeeProfiles.AsNoTracking().Where(x => x.Id != entity.Id);
        if (entity.NationalCode != null)
        {
            var id = await FindIdAsync(others.Where(x => x.NationalCode == entity.NationalCode), ct);
            if (id.HasValue) return Conflict(EmployeeConflictField.NationalCode, id);
        }
        if (entity.BirthCertificateNumber != null)
        {
            var id = await FindBirthCertificateConflictAsync(others, entity.BirthCertificateNumber, ct);
            if (id.HasValue) return Conflict(EmployeeConflictField.BirthCertificateNumber, id);
        }
        if (entity.AppUserId != null)
        {
            var id = await FindIdAsync(others.Where(x => x.AppUserId == entity.AppUserId), ct);
            if (id.HasValue) return Conflict(EmployeeConflictField.Account, id);
        }
        var codeId = await FindIdAsync(others.Where(x => x.PersonnelCode == entity.PersonnelCode), ct);
        return codeId.HasValue ? Conflict(EmployeeConflictField.PersonnelCode, codeId) : null;
    }

    private static Task<Guid?> FindBirthCertificateConflictAsync(IQueryable<EmployeeProfile> others, string number, CancellationToken ct) =>
        // Legacy records may contain Persian or Arabic-Indic digits. Keep
        // comparison server-side and preserve meaningful leading zeroes.
        FindIdAsync(others.Where(x => x.BirthCertificateNumber != null &&
            x.BirthCertificateNumber.Trim()
                .Replace("۰", "0").Replace("۱", "1").Replace("۲", "2").Replace("۳", "3").Replace("۴", "4").Replace("۵", "5").Replace("۶", "6").Replace("۷", "7").Replace("۸", "8").Replace("۹", "9")
                .Replace("٠", "0").Replace("١", "1").Replace("٢", "2").Replace("٣", "3").Replace("٤", "4").Replace("٥", "5").Replace("٦", "6").Replace("٧", "7").Replace("٨", "8").Replace("٩", "9") == number), ct);

    private static Task<Guid?> FindIdAsync(IQueryable<EmployeeProfile> query, CancellationToken ct) =>
        query.OrderBy(x => x.Id).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);

    private static EmployeeSaveResult Conflict(EmployeeConflictField field, Guid? id = null) =>
        new(EmployeeSaveStatus.Conflict) { ConflictField = field, ConflictingEmployeeId = id };
}
