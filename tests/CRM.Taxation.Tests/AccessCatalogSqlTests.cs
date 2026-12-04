using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.Reports.Dtos;
using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.EndPoint.FrontEnd.Controllers;
using CRM.EndPoint.FrontEnd.Models;
using CRM.EndPoint.FrontEnd.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.Infrastructures.Sql;
using CRM.Infrastructures.Sql.AccessCatalog;
using Generics.Infrastructures.Sql;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CRM.Taxation.Tests;

public sealed class AccessCatalogSqlFactAttribute : FactAttribute
{
    public AccessCatalogSqlFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("VAZIN_ACCESS_LOCALDB_TESTS") != "1")
            Skip = "Requires SQL Server LocalDB.";
    }
}

public sealed class AccessCatalogSqlTests
{
    [AccessCatalogSqlFact]
    public async Task ScopedSnapshotsIsolateUsersAndDetectRevocation()
    {
        var connection = $@"Server=(localdb)\MSSQLLocalDB;Database=VazinAccessTests_{Guid.NewGuid():N};Integrated Security=true;TrustServerCertificate=true";
        var options = new DbContextOptionsBuilder<UserContextDb>().UseSqlServer(connection).Options;
        await using var users = new UserContextDb(options);
        await users.Database.EnsureCreatedAsync();
        try
        {
            var actor = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
            var other = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
            var own = new IdentityRole("OwnGrant") { Id = Guid.NewGuid().ToString() };
            var all = new IdentityRole("AllGrant") { Id = Guid.NewGuid().ToString() };
            var entity = new AccessEntity { Key = "Report", ModelFullName = "Report", DbContextName = "CRM" };
            var permission = new AccessPermission { AccessEntity = entity, Key = "Edit", SupportsScope = true };
            var reportView = new AccessPermission { AccessEntity = entity, Key = "View", SupportsScope = true };
            users.AddRange(actor, other, own, all, permission, reportView);
            users.UserRoles.AddRange(new IdentityUserRole<string> { UserId = actor.Id, RoleId = own.Id },
                new IdentityUserRole<string> { UserId = actor.Id, RoleId = all.Id });
            users.AccessRolePermissions.AddRange(
                new AccessRolePermission { RoleId = own.Id, AccessPermissionId = permission.Id, Scope = AccessScopes.Own },
                new AccessRolePermission { RoleId = all.Id, AccessPermissionId = permission.Id, Scope = AccessScopes.All },
                new AccessRolePermission { RoleId = all.Id, AccessPermissionId = reportView.Id, Scope = AccessScopes.All });
            await users.SaveChangesAsync();

            using var crm = new CRMContextDb(new DbContextOptions<CRMContextDb>());
            var access = new AccessScopeService(users);
            const string key = "Report.Edit";
            await access.PreloadAsync([actor.Id, other.Id], default);
            Assert.Equal(AccessScopes.All, await access.GetEffectiveScopeAsync(actor.Id, key, default));
            Assert.Equal(AccessScopes.None, await access.GetEffectiveScopeAsync(other.Id, key, default));
            Assert.True(await access.IsSnapshotCurrentAsync(actor.Id, default));
            await CheckReportEntryPointsAsync(users, crm, access, actor.Id);

            await using var administrator = new UserContextDb(options);
            var personal = new AccessUserPermission
                { UserId = actor.Id, AccessPermissionId = permission.Id, IsAllowed = false };
            administrator.AccessUserPermissions.Add(personal);
            await administrator.SaveChangesAsync();
            Assert.False(await access.IsSnapshotCurrentAsync(actor.Id, default));
            Assert.Equal(AccessScopes.All, await access.GetEffectiveScopeAsync(actor.Id, key, default));

            var next = new AccessScopeService(users);
            Assert.Equal(AccessScopes.None, await next.GetEffectiveScopeAsync(actor.Id, key, default));
            Assert.Equal(AccessScopes.None, await next.GetEffectiveScopeAsync(other.Id, key, default));

            personal.IsAllowed = true;
            personal.Scope = AccessScopes.AllExceptSelectedUsers;
            administrator.AccessUserScopeMembers.Add(new AccessUserScopeMember
                { UserId = actor.Id, AccessPermissionId = permission.Id, TargetUserId = other.Id });
            await administrator.SaveChangesAsync();
            var scoped = new AccessScopeService(users);
            var owners = await scoped.GetDocumentOwnerAccessAsync(actor.Id, key, default);
            Assert.True(owners.Allows(actor.Id));
            Assert.False(owners.Allows(other.Id));

            await administrator.Users.Where(row => row.Id == other.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.IsEmployee, false));
            Assert.False(await scoped.IsSnapshotCurrentAsync(actor.Id, default));
            var afterEligibilityChange = new AccessScopeService(users);
            Assert.False((await afterEligibilityChange.GetDocumentOwnerAccessAsync(actor.Id, key, default)).Allows(actor.Id));
        }
        finally
        {
            await users.Database.EnsureDeletedAsync();
        }
    }

    [AccessCatalogSqlFact]
    public async Task GrantMutationRechecksActorAndSerializesVoucherLock()
    {
        var connection = $@"Server=(localdb)\MSSQLLocalDB;Database=VazinAccessTests_{Guid.NewGuid():N};Integrated Security=true;TrustServerCertificate=true";
        var options = new DbContextOptionsBuilder<UserContextDb>().UseSqlServer(connection).Options;
        await using var users = new UserContextDb(options);
        await users.Database.EnsureCreatedAsync();
        try
        {
            var actor = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
            var target = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
            var settings = new AccessEntity { Key = "ASetting", DbContextName = "Fixture", ModelFullName = "Settings" };
            var permissions = new[] { "View", "ViewAccess", "ManageAccess" }.Select(action =>
                new AccessPermission { AccessEntity = settings, Key = action }).ToArray();
            users.AddRange(actor, target);
            users.AccessUserPermissions.AddRange(permissions.Select(permission => new AccessUserPermission
                { UserId = actor.Id, AccessPermission = permission, IsAllowed = true, Scope = AccessScopes.All }));
            await users.SaveChangesAsync();

            using var crm = new CRMContextDb(new DbContextOptions<CRMContextDb>());
            var scopes = new AccessScopeService(users);
            var subject = new Subject(actor.Id);
            var access = new DocumentAccessService(subject, scopes, crm, new SalesDocumentAccess(scopes));
            Assert.Equal(new[] { actor.Id }, await access.AllowedRecipientsAsync(
                [actor.Id, target.Id], [new("ASetting")], default));
            var history = new AccessHistoryService(users, new UpperInvariantLookupNormalizer(), crm);
            var repo = new AccessCatalogRepository(users, null!, scopes, subject, history, crm);
            var view = permissions[0];
            var assignment = await repo.PermissionAssignmentsAsync(view.Id, null, "all", 1, default);
            var revision = assignment!.Users.Single(row => row.Id == target.Id).Revision;
            var draft = new PermissionGrantDraft(view.Id, "user", target.Id, revision, true, AccessScopes.All, []);

            await using var otherRequest = new UserContextDb(options);
            await otherRequest.AccessUserPermissions.Where(row => row.UserId == actor.Id && row.AccessPermissionId == permissions[2].Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.IsAllowed, false));
            Assert.True(await access.HasAsync("ASetting", "ManageAccess", default));
            Assert.False(await access.IsWriteAuthorityCurrentAsync(default));
            Assert.True((await repo.SavePermissionGrantAsync(draft, default)).Forbidden);
            Assert.False(await otherRequest.AccessUserPermissions.AnyAsync(row => row.UserId == target.Id));
            Assert.False(await otherRequest.AccessHistoryEntries.AnyAsync());

            await otherRequest.AccessUserPermissions.Where(row => row.UserId == actor.Id && row.AccessPermissionId == permissions[2].Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.IsAllowed, true));

            // Fail the history update after the grant write, in this isolated fixture only.
            await otherRequest.Database.ExecuteSqlRawAsync(
                "ALTER TABLE dbo.AccessHistoryEntries ADD CONSTRAINT CK_TestHistoryCompletion " +
                "CHECK ([Action] <> 'SavePermissionGrant' OR [AfterJson] IS NULL)");
            await Assert.ThrowsAsync<DbUpdateException>(() => repo.SavePermissionGrantAsync(draft, default));
            Assert.False(await otherRequest.AccessUserPermissions.AnyAsync(row => row.UserId == target.Id));
            Assert.False(await otherRequest.AccessHistoryEntries.AnyAsync());
            await otherRequest.Database.ExecuteSqlRawAsync(
                "ALTER TABLE dbo.AccessHistoryEntries DROP CONSTRAINT CK_TestHistoryCompletion");

            Assert.True((await repo.SavePermissionGrantAsync(draft, default)).Success);
            Assert.True((await repo.SavePermissionGrantAsync(draft, default)).Conflict);
            Assert.Equal(1, await otherRequest.AccessHistoryEntries.CountAsync(row =>
                row.Action == "SavePermissionGrant" && row.AfterJson != null && row.ChangeCount == 1));
            Assert.Equal(AccessScopes.All, await new AccessScopeService(otherRequest)
                .GetEffectiveScopeAsync(target.Id, "ASetting.View", default));

            await using var first = await users.Database.BeginTransactionAsync();
            await using var second = await otherRequest.Database.BeginTransactionAsync();
            const string voucher = "WarehouseVoucher:test";
            Assert.True(await SqlTransactionLock.TryAcquireAsync(users, voucher, default));
            Assert.False(await SqlTransactionLock.TryAcquireAsync(otherRequest, voucher, default));
            await first.CommitAsync();
            Assert.True(await SqlTransactionLock.TryAcquireAsync(otherRequest, voucher, default));
            await second.RollbackAsync();
        }
        finally
        {
            await users.Database.EnsureDeletedAsync();
        }
    }

    private static async Task CheckReportEntryPointsAsync(UserContextDb users, CRMContextDb crm, AccessScopeService scopes, string userId)
    {
        var documents = new DocumentAccessPolicy(new DocumentAccessService(new Subject(userId), scopes, crm,
            new SalesDocumentAccess(scopes)));
        var dispatcher = new ReportDispatcher();
        var report = new ReportController(dispatcher, documents);
        var dashboard = new DashboardController(null!, null!, crm, users, documents, dispatcher)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var filter = new ReportFilterVModel { Count = 50 };
        Assert.IsType<ForbidResult>(await dashboard.GetDashboardReports(filter));
        Assert.Equal(0, dispatcher.Queries);
        Assert.IsType<OkObjectResult>(await report.GetAllReportPartial(filter));
        Assert.Equal(1, dispatcher.Queries);
    }

    private sealed record Subject(string UserId) : IAccessSubject
    {
        public bool IsAuthenticated => true;
    }

    private sealed class ReportDispatcher : ICqrsDispatcher
    {
        public int Queries { get; private set; }

        public Task<TResult> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken = default)
        {
            Queries++;
            return Task.FromResult((TResult)(object)new ReportPartialResult(0, ""));
        }

        public Task<TResult> CommandAsync<TResult>(ICommand<TResult> command, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
