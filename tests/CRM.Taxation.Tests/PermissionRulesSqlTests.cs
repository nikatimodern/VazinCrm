#nullable enable
using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.AccessCatalog.Policies;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.EndPoint.FrontEnd.Controllers;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.Core.Domain.Deals.Entities;
using CRM.Core.Domain.Deals.Repositories;
using CRM.Core.Domain.Querying;
using CRM.Core.Domain.Customers.Entities;
using CRM.Core.Domain.Customers.Enum;
using CRM.Core.Domain.Customers.Repositories;
using CRM.Core.Domain.Carizos.Entities;
using CRM.Core.Domain.Carizos.Enum;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Accountancies.Enum;
using CRM.Core.Domain.CallRecordings.Entities;
using CRM.Infrastructures.Sql.Carizos.Repositories;
using CRM.Infrastructures.Sql.Deals.Repositories;
using CRM.Infrastructures.Sql.Customers.Repositories;
using CRM.Core.Domain.Deals.Enums;
using CRM.Core.Domain.Factors.Entities;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.Attachments.Entities;
using CRM.Core.Domain.Attachments.Enum;
using CRM.Core.Domain.Warehouses.Entities;
using CRM.Core.Domain.Warehouses.Enums;
using CRM.Infrastructures.Sql.AccessCatalog;
using CRM.Infrastructures.Sql.AccessCatalog.Policies;
using CRM.Infrastructures.Sql.Migrations.UserContextDbMigrations;
using Generics.Infrastructures.Sql;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace CRM.Taxation.Tests;

public sealed partial class TaxationSqlTests
{
    [TaxationSqlFact]
    public async Task WarehouseParentConditionsFilterDestinationsProductsAndMovements()
    {
        await using var db = Open();
        var connection = new SqlConnectionStringBuilder(options.Extensions.OfType<RelationalOptionsExtension>().Single().ConnectionString);
        connection.InitialCatalog += "_Identity";
        await using var users = new UserContextDb(new DbContextOptionsBuilder<UserContextDb>().UseSqlServer(connection.ConnectionString).Options);
        await users.Database.EnsureCreatedAsync(Ct);
        var actor = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        users.Add(actor);
        var warehouse = new AccessEntity { Key = "Warehouse", DbContextName = "Fixture", ModelFullName = nameof(Warehouse) };
        var product = new AccessEntity { Key = "WarehouseProduct", DbContextName = "Fixture", ModelFullName = nameof(WarehouseProduct) };
        var voucher = new AccessEntity { Key = "WarehouseVoucher", DbContextName = "Fixture", ModelFullName = nameof(WarehouseVoucher) };
        var transaction = new AccessEntity { Key = "WarehouseTransaction", DbContextName = "Fixture", ModelFullName = nameof(WarehouseTransaction) };
        var validType = new PermissionCondition("warehouse-type", nameof(WarehouseType.انبار_گردشی), PermissionConditionOperator.Equal);
        var warehouseRule = PermissionRuleStorage.Write(new([new(PermissionConditionTarget.Record, [validType])], []));
        var transactionRule = PermissionRuleStorage.Write(new(null, [new(new("WarehouseProduct", "View"), PermissionDependencyKind.AnyScope)]));
        foreach (var group in new[] { warehouse, product, voucher, transaction })
            users.AccessUserPermissions.Add(new() { UserId = actor.Id, IsAllowed = true, Scope = AccessScopes.All,
                AccessPermission = new() { AccessEntity = group, Key = "View", RuleSettings = group == warehouse ? warehouseRule : group == transaction ? transactionRule : null } });
        var create = new AccessUserPermission
        {
            UserId = actor.Id, IsAllowed = true, Scope = AccessScopes.All,
            ConditionSettings = PermissionAssignmentStorage.Write(new(PermissionConditionMode.Custom,
                [new(PermissionConditionTarget.Record, [new("warehouse-voucher-status", nameof(WarehouseVoucherStatusEnum.در_انتظار_تایید_تامین), PermissionConditionOperator.Equal)])])),
            AccessPermission = new()
            {
                AccessEntity = voucher, Key = "Create",
                RuleSettings = PermissionRuleStorage.Write(new(null, [new(new("Warehouse", "View"), PermissionDependencyKind.Record, "warehouse")]))
            }
        };
        users.AccessUserPermissions.AddRange(create,
            new() { UserId = actor.Id, IsAllowed = true, AccessPermission = new() { AccessEntity = product, Key = "Create" } },
            new()
            {
                UserId = actor.Id, IsAllowed = true,
                ConditionSettings = PermissionAssignmentStorage.Write(new(PermissionConditionMode.Custom,
                    [new(PermissionConditionTarget.Record,
                        [new("warehouse-transaction-type", nameof(WarehouseTransactionTypeEnum.ورود), PermissionConditionOperator.Equal)])])),
                AccessPermission = new()
                {
                    AccessEntity = transaction, Key = "Create",
                    RuleSettings = PermissionRuleStorage.Write(new(null, [new(new("WarehouseProduct", "View"), PermissionDependencyKind.Record, "product")]))
                }
            });
        await users.SaveChangesAsync(Ct);
        var available = new Warehouse { Title = "Available", WarehouseType = WarehouseType.انبار_گردشی };
        var restricted = new Warehouse { Title = "Restricted", WarehouseType = WarehouseType.انبار_ضایعات };
        var visibleProduct = new WarehouseProduct { Warehouse = available };
        var hiddenProduct = new WarehouseProduct { Warehouse = restricted };
        var visibleMovement = new WarehouseTransaction { WarehouseProduct = visibleProduct, Weight = 1 };
        var hiddenMovement = new WarehouseTransaction { WarehouseProduct = hiddenProduct, Weight = 1 };
        db.AddRange(visibleMovement, hiddenMovement);
        await db.SaveChangesAsync(Ct);

        var scopes = new AccessScopeService(users);
        var access = new DocumentAccessService(new RuleSubject(actor.Id), scopes, db, new SalesDocumentAccess(scopes));
        Assert.True(await access.CanWarehouseScopeAsync("WarehouseTransaction", "View", available.Id, Ct));
        Assert.False(await access.CanWarehouseScopeAsync("WarehouseTransaction", "View", restricted.Id, Ct));
        Assert.Equal(visibleProduct.Id, Assert.Single(await access.AllowedIdsAsync("WarehouseProduct", "View", [visibleProduct.Id, hiddenProduct.Id], Ct)));
        Assert.Equal(visibleMovement.Id, Assert.Single(await access.AllowedIdsAsync("WarehouseTransaction", "View", [visibleMovement.Id, hiddenMovement.Id], Ct)));

        var proposed = new WarehouseVoucher
        {
            WarehouseId = available.Id, Status = WarehouseVoucherStatusEnum.در_انتظار_تایید_تامین,
            WarehouseProductVouchers = [new() { WarehouseProductId = visibleProduct.Id, Weight = 1 }]
        };
        Assert.True(await access.CanCreateAsync(proposed, Ct));
        var stored = new WarehouseVoucher
        {
            WarehouseId = proposed.WarehouseId, Status = proposed.Status,
            WarehouseProductVouchers = [new() { WarehouseProductId = visibleProduct.Id, Weight = 1 }]
        };
        db.Add(stored);
        await db.SaveChangesAsync(Ct);
        Assert.True(await access.CanAsync("WarehouseVoucher", "Create", stored.Id, Ct));

        Assert.True(await access.CanCreateAsync(new WarehouseProduct { WarehouseId = available.Id }, Ct));
        Assert.False(await access.CanCreateAsync(new WarehouseProduct { WarehouseId = restricted.Id }, Ct));
        var incoming = new WarehouseTransaction { WarehouseProductId = visibleProduct.Id, TransactionType = WarehouseTransactionTypeEnum.ورود };
        Assert.True(await access.CanCreateAsync(incoming, Ct));
        incoming.WarehouseVoucherId = stored.Id;
        Assert.True(await access.CanCreateAsync(incoming, Ct));
        incoming.WarehouseVoucherId = Guid.NewGuid();
        Assert.False(await access.CanCreateAsync(incoming, Ct));
        incoming.WarehouseVoucherId = null;
        incoming.TransactionType = WarehouseTransactionTypeEnum.خروج;
        Assert.False(await access.CanCreateAsync(incoming, Ct));
        incoming.TransactionType = WarehouseTransactionTypeEnum.ورود;
        incoming.WarehouseProductId = hiddenProduct.Id;
        Assert.False(await access.CanCreateAsync(incoming, Ct));

        proposed.Status = WarehouseVoucherStatusEnum.تحویل_شده;
        Assert.False(await access.CanCreateAsync(proposed, Ct));
        proposed.Status = WarehouseVoucherStatusEnum.در_انتظار_تایید_تامین;
        proposed.WarehouseProductVouchers[0].WarehouseProductId = hiddenProduct.Id;
        Assert.False(await access.CanCreateAsync(proposed, Ct));
        proposed.WarehouseId = restricted.Id;
        Assert.False(await access.CanCreateAsync(proposed, Ct));
    }

    [TaxationSqlFact]
    public async Task PaymentApprovalUsesTheExactPermissionWithItsConfiguredDependency()
    {
        await using var db = Open();
        var connection = new SqlConnectionStringBuilder(options.Extensions.OfType<RelationalOptionsExtension>().Single().ConnectionString);
        connection.InitialCatalog += "_Identity";
        await using var users = new UserContextDb(new DbContextOptionsBuilder<UserContextDb>().UseSqlServer(connection.ConnectionString).Options);
        await users.Database.EnsureCreatedAsync(Ct);
        var actor = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        var payment = new AccessEntity { Key = "Accountancy", DbContextName = "Fixture", ModelFullName = nameof(Accountancy) };
        var customer = new AccessEntity { Key = "Customer", DbContextName = "Fixture", ModelFullName = nameof(Customer) };
        var prerequisite = new AccessUserPermission
        {
            UserId = actor.Id, IsAllowed = false,
            AccessPermission = new() { AccessEntity = customer, Key = "View", SupportsScope = true }
        };
        users.Add(actor);
        users.AccessUserPermissions.AddRange(prerequisite,
            new() { UserId = actor.Id, IsAllowed = true, AccessPermission = new() { AccessEntity = payment, Key = "View" } },
            new()
            {
                UserId = actor.Id, IsAllowed = true, AccessPermission = new()
                {
                    AccessEntity = payment, Key = "ApproveDepositCash", SupportsScope = true,
                    RuleSettings = PermissionRuleStorage.Write(new(null, [new(new("Customer", "View"), PermissionDependencyKind.AnyScope)]))
                }
            });
        await users.SaveChangesAsync(Ct);
        var cash = new Accountancy { AccType = AcEnum.واریزی, PayType = PayTypeEnum.نقدی };
        var cheque = new Accountancy { AccType = AcEnum.واریزی, PayType = PayTypeEnum.چکی };
        db.AddRange(cash, cheque);
        await db.SaveChangesAsync(Ct);

        DocumentAccessService Access()
        {
            var scopes = new AccessScopeService(users);
            return new(new RuleSubject(actor.Id), scopes, db, new SalesDocumentAccess(scopes));
        }

        Assert.False(await Access().CanAsync("Accountancy", "Approve", cash.Id, Ct));
        Assert.False((await Access().GetCartableAccessAsync(Ct)).Invoice);
        prerequisite.IsAllowed = true;
        await users.SaveChangesAsync(Ct);
        var access = Access();
        Assert.True((await access.GetCartableAccessAsync(Ct)).Invoice);
        Assert.True(await access.CanAsync("Accountancy", "ApproveDepositCash", cash.Id, Ct));
        Assert.True(await access.AllowsRowAsync(cash, "Approve", Ct));
        Assert.Equal(cash.Id, Assert.Single(await access.AllowedIdsAsync("Accountancy", "Approve", [cash.Id, cheque.Id], Ct)));
    }

    [TaxationSqlFact]
    public async Task PublishedReleaseReadSeedPreservesRolelessReadersAndExplicitDenies()
    {
        await using var db = Open();
        var connection = new SqlConnectionStringBuilder(options.Extensions.OfType<RelationalOptionsExtension>().Single().ConnectionString);
        connection.InitialCatalog += "_Identity";
        await using var users = new UserContextDb(new DbContextOptionsBuilder<UserContextDb>().UseSqlServer(connection.ConnectionString).Options);
        await users.Database.EnsureCreatedAsync(Ct);
        var existing = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        var entity = new AccessEntity { Key = "ReleaseNote", DbContextName = "Fixture", ModelFullName = "ReleaseNote" };
        users.AddRange(existing, entity, new AccessPermission { AccessEntity = entity, Key = "View" });
        await users.SaveChangesAsync(Ct);

        var migration = new RegisterPublishedReleaseNotesAccess();
        var seed = users.GetService<IMigrationsSqlGenerator>()
            .Generate(migration.UpOperations.Skip(1).ToArray()).Single().CommandText;
        await users.Database.ExecuteSqlRawAsync(seed, Ct);
        await users.Database.ExecuteSqlRawAsync(seed, Ct);

        var future = new AppUser { Id = Guid.NewGuid().ToString(), IsCustomer = true, PersonId = Guid.NewGuid() };
        users.Add(future);
        await users.SaveChangesAsync(Ct);
        var permission = await users.AccessPermissions.SingleAsync(row => row.Key == "ReadPublished", Ct);

        DocumentAccessService AccessFor(string id)
        {
            var scopes = new AccessScopeService(users);
            return new(new RuleSubject(id), scopes, db, new SalesDocumentAccess(scopes));
        }

        Assert.True(await AccessFor(existing.Id).HasAsync("ReleaseNote", "ReadPublished", Ct));
        var futureAccess = AccessFor(future.Id);
        Assert.True(await futureAccess.HasAsync("ReleaseNote", "ReadPublished", Ct));
        Assert.False(await futureAccess.HasAsync("ReleaseNote", "View", Ct));
        Assert.False(await AccessFor(Guid.NewGuid().ToString()).HasAsync("ReleaseNote", "ReadPublished", Ct));

        users.AccessUserPermissions.Add(new() { UserId = existing.Id, AccessPermission = permission, IsAllowed = false });
        await users.SaveChangesAsync(Ct);
        Assert.False(await AccessFor(existing.Id).HasAsync("ReleaseNote", "ReadPublished", Ct));
    }

    [TaxationSqlFact]
    public async Task StoredPermissionGraphControlsSqlAndRestoresWithoutDiscardingGrants()
    {
        await using var db = Open();
        var connection = new SqlConnectionStringBuilder(options.Extensions.OfType<RelationalOptionsExtension>().Single().ConnectionString);
        connection.InitialCatalog += "_Identity";
        await using var users = new UserContextDb(new DbContextOptionsBuilder<UserContextDb>()
            .UseSqlServer(connection.ConnectionString).Options);
        await users.Database.EnsureCreatedAsync(Ct);
        var actor = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        var denied = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        users.AddRange(actor, denied);

        AccessPermission[] Register(string entity, params string[] actions)
        {
            var group = new AccessEntity { Key = entity, DbContextName = "Fixture", ModelFullName = entity };
            return actions.Select(action =>
            {
                var permission = new AccessPermission { AccessEntity = group, Key = action };
                users.AccessUserPermissions.Add(new() { UserId = actor.Id, AccessPermission = permission, IsAllowed = true, Scope = AccessScopes.All });
                return permission;
            }).ToArray();
        }

        Register("ASetting", "View", "ViewAccess", "ManageAccess", "RestoreAccessHistory");
        var deal = Register("Deal", "View", "Edit");
        var customer = Register("Customer", "View").Single();
        await users.SaveChangesAsync(Ct);
        var schema = new AddPermissionRules();
        var generator = users.GetService<IMigrationsSqlGenerator>();
        foreach (var command in generator.Generate(schema.DownOperations).Concat(generator.Generate(schema.UpOperations)))
            await users.Database.ExecuteSqlRawAsync(command.CommandText, Ct);
        Assert.Equal(7, await users.AccessUserPermissions.CountAsync(Ct));

        var visibleCustomer = new Customer { CompanyName = "Eligible", RoleType = RoleTypeEnum.مشتری };
        var hiddenCustomer = new Customer { CompanyName = "Supplier", RoleType = RoleTypeEnum.تامین_کننده };
        var allowed = new Deal { Customer = visibleCustomer, FinancialStatus = DealFinancialStausEnum.تایید_نشده };
        var excludedByDefault = new Deal { Customer = visibleCustomer, FinancialStatus = DealFinancialStausEnum.تایید_شده };
        var excludedByLink = new Deal { Customer = hiddenCustomer, FinancialStatus = DealFinancialStausEnum.تایید_نشده };
        db.AddRange(allowed, excludedByDefault, excludedByLink);
        await db.SaveChangesAsync(Ct);

        var actorSubject = new RuleSubject(actor.Id);
        var scopes = new AccessScopeService(users);
        var history = new AccessHistoryService(users, new UpperInvariantLookupNormalizer(), db);
        var writer = new AccessCatalogRepository(users, null!, scopes, actorSubject, history, db);
        var access = new DocumentAccessService(actorSubject, scopes, db, new SalesDocumentAccess(scopes));
        Assert.True(await access.CanAsync("Deal", "View", excludedByDefault.Id, Ct));
        var dealEditor = (await writer.PermissionRulesAsync(deal[0].Id, Ct))!;
        var link = new PermissionDependency(new("Customer", "View"), PermissionDependencyKind.Record, "customer");
        Assert.Contains(link, dealEditor.DependencyChoices);
        var customerCondition = new PermissionCondition("customer-category", nameof(RoleTypeEnum.مشتری), PermissionConditionOperator.Equal);
        Assert.True((await writer.SavePermissionRulesAsync(new(customer.Id, dealEditor.Revision,
            new([new(PermissionConditionTarget.Record, [customerCondition])], [])), Ct)).Result.Success);
        var dealCondition = new PermissionCondition("deal-financial-status", nameof(DealFinancialStausEnum.تایید_نشده), PermissionConditionOperator.Equal);
        var settings = new PermissionRuleSettings([new(PermissionConditionTarget.Record, [dealCondition])], [link]);
        Assert.True((await writer.SavePermissionRulesAsync(new(deal[0].Id, dealEditor.Revision, settings), Ct)).Result.Conflict);
        var updatedEditor = (await writer.PermissionRulesAsync(deal[0].Id, Ct))!;
        Assert.Contains("Deal.Edit", updatedEditor.Impact.Permissions);
        var forbiddenScopes = new AccessScopeService(users);
        var forbidden = new AccessCatalogRepository(users, null!, forbiddenScopes, new RuleSubject(denied.Id), history, db);
        Assert.True((await forbidden.SavePermissionRulesAsync(new(deal[0].Id, updatedEditor.Revision, settings), Ct)).Result.Forbidden);
        var saved = await writer.SavePermissionRulesAsync(new(deal[0].Id, updatedEditor.Revision, settings), Ct);
        Assert.True(saved.Result.Success, saved.Result.Error);
        Assert.Equal(actor.Id, Assert.Single(saved.AffectedUsers!));
        Assert.False(await access.IsWriteAuthorityCurrentAsync(Ct));

        DocumentAccessService Fresh()
        {
            var current = new AccessScopeService(users);
            return new(actorSubject, current, db, new SalesDocumentAccess(current));
        }

        var filtered = Fresh();
        Assert.True(await filtered.CanAsync("Deal", "Edit", allowed.Id, Ct));
        Assert.False(await filtered.CanAsync("Deal", "View", excludedByLink.Id, Ct));
        Assert.False(await filtered.AllowsRowAsync(excludedByDefault, "View", Ct));
        var ids = new[] { allowed.Id, excludedByDefault.Id, excludedByLink.Id };
        Assert.Equal(allowed.Id, Assert.Single(await filtered.AllowedIdsAsync("Deal", "View", ids, Ct)));
        Assert.Equal(allowed.Id, Assert.Single(await (await filtered.ApplyAsync(db.Deals.AsNoTracking().Where(row => ids.Contains(row.Id)), "View", Ct))
            .Select(row => row.Id).ToArrayAsync(Ct)));
        var customerEditor = (await writer.PermissionRulesAsync(customer.Id, Ct))!;
        var cyclic = await writer.SavePermissionRulesAsync(new(customer.Id, customerEditor.Revision,
            new(null, [new(new("Deal", "View"), PermissionDependencyKind.AnyScope)])), Ct);
        Assert.False(cyclic.Result.Success);
        await Assert.ThrowsAsync<SqlException>(() => users.Database.ExecuteSqlRawAsync(generator.Generate(schema.DownOperations).First().CommandText, Ct));
        var lastEdit = await users.AccessHistoryEntries.Where(row => row.Action == "SavePermissionRules" && row.AfterJson != null)
            .OrderByDescending(row => row.CreatedAtUtc).FirstAsync(Ct);
        var preview = await history.PreviewAsync(lastEdit.Id, "single", Ct);
        var restored = await history.RestoreAsync(lastEdit.Id, "single", preview!.Revision, actor.Id, Ct);
        Assert.Equal(200, restored.Status);
        Assert.True(await Fresh().CanAsync("Deal", "View", excludedByDefault.Id, Ct));
        Assert.Equal(7, await users.AccessUserPermissions.CountAsync(Ct));
    }

    [TaxationSqlFact]
    public async Task CustomerDirectoryFiltersBeforePaginationAndProtectsCascadeDeletion()
    {
        await using var db = Open();
        var connection = new SqlConnectionStringBuilder(options.Extensions.OfType<RelationalOptionsExtension>().Single().ConnectionString);
        connection.InitialCatalog += "_Identity";
        await using var users = new UserContextDb(new DbContextOptionsBuilder<UserContextDb>()
            .UseSqlServer(connection.ConnectionString).Options);
        await users.Database.EnsureCreatedAsync(Ct);

        var employee = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        var entity = new AccessEntity { Key = "Customer", DbContextName = "Fixture", ModelFullName = nameof(Customer) };
        var condition = new PermissionCondition("customer-category", nameof(RoleTypeEnum.مشتری), PermissionConditionOperator.Equal);
        var settings = PermissionAssignmentStorage.Write(new(PermissionConditionMode.Custom,
            [new(PermissionConditionTarget.Record, [condition])]));
        users.Add(employee);
        users.AccessUserPermissions.AddRange(
            new() { UserId = employee.Id, IsAllowed = true, Scope = AccessScopes.All, ConditionSettings = settings,
                AccessPermission = new() { AccessEntity = entity, Key = "View", SupportsScope = true } },
            new() { UserId = employee.Id, IsAllowed = true, Scope = AccessScopes.All,
                AccessPermission = new() { AccessEntity = entity, Key = "Delete", SupportsScope = true } });
        await users.SaveChangesAsync(Ct);

        var allowed = new Customer { Id = Guid.NewGuid(), CompanyName = "Allowed", Mobile = "09000000010", RoleType = RoleTypeEnum.مشتری };
        var withDocument = new Customer { Id = Guid.NewGuid(), CompanyName = "Linked", RoleType = RoleTypeEnum.مشتری };
        var supplier = new Customer { Id = Guid.NewGuid(), CompanyName = "Denied", Mobile = "09000000011", RoleType = RoleTypeEnum.تامین_کننده };
        db.AddRange(allowed, supplier, withDocument, new PreFactor { Id = Guid.NewGuid(), CustomerId = withDocument.Id });
        await db.SaveChangesAsync(Ct);

        var scopes = new AccessScopeService(users);
        var documents = new DocumentAccessService(new RuleSubject(employee.Id), scopes, db, new SalesDocumentAccess(scopes));
        var repository = new CustomerRepository(db, users, documents);
        Assert.True(await documents.HasViewAsync("Customer", Ct));
        Assert.Null(await repository.GetByMobileAsync(supplier.Mobile, Ct));
        Assert.Equal(allowed.Id, (await repository.GetByMobileAsync(allowed.Mobile, Ct))!.Id);
        Assert.DoesNotContain(await repository.GetListAsync(new(0, 10, -1, -1), Ct), row => row.Id == supplier.Id);
        var table = await repository.GetTableAsync(new(null, 0, 1, null, true, null, allowed.Juridical), Ct);
        Assert.Equal(2, table.RecordsFiltered);
        Assert.Equal(allowed.Id, Assert.Single(await repository.GetDeletableIdsAsync([allowed.Id, withDocument.Id, supplier.Id], Ct)));
    }

    [TaxationSqlFact]
    public async Task OverdueDealsUseRecordRulesForListCountDetailsAndFollowUp()
    {
        await using var db = Open();
        var connection = new SqlConnectionStringBuilder(options.Extensions.OfType<RelationalOptionsExtension>().Single().ConnectionString);
        connection.InitialCatalog += "_Identity";
        await using var users = new UserContextDb(new DbContextOptionsBuilder<UserContextDb>()
            .UseSqlServer(connection.ConnectionString).Options);
        await users.Database.EnsureCreatedAsync(Ct);

        var employee = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        var entity = new AccessEntity { Key = "Deal", DbContextName = "Fixture", ModelFullName = nameof(Deal) };
        AccessUserPermission Grant(string action, string? conditions = null) => new()
        {
            UserId = employee.Id, IsAllowed = true, Scope = AccessScopes.All, ConditionSettings = conditions,
            AccessPermission = new() { AccessEntity = entity, Key = action, SupportsScope = true }
        };
        var condition = new PermissionCondition("deal-financial-status", nameof(DealFinancialStausEnum.تایید_نشده),
            PermissionConditionOperator.Equal);
        var settings = PermissionAssignmentStorage.Write(new(PermissionConditionMode.Custom,
            [new(PermissionConditionTarget.Record, [condition])]));
        users.Add(employee);
        users.AddRange(Grant("ViewOverdue", settings), Grant("ManageFollowUp"), Grant("ChangeStatus"));
        await users.SaveChangesAsync(Ct);

        var now = DateTime.Now;
        var allowed = new Deal
        {
            Id = Guid.NewGuid(), CreateDate = now.AddDays(-40), Status = DealStatusEnum.باز,
            UserCreatorID = employee.Id, FinancialStatus = DealFinancialStausEnum.تایید_نشده
        };
        var denied = new Deal
        {
            Id = Guid.NewGuid(), CreateDate = now.AddDays(-40), Status = DealStatusEnum.باز,
            UserCreatorID = Guid.NewGuid().ToString(), FinancialStatus = DealFinancialStausEnum.تایید_شده
        };
        db.AddRange(allowed, denied, new PreFactor { Id = Guid.NewGuid(), Deal = allowed, UserCreatorID = employee.Id });
        await db.SaveChangesAsync(Ct);

        var scopes = new AccessScopeService(users);
        var documentAccess = new DocumentAccessService(new RuleSubject(employee.Id), scopes, db, new SalesDocumentAccess(scopes));
        var repository = new OverdueDealRepository(db, documentAccess);
        var cutoff = now.AddDays(-14);
        var filter = new QueryFilter(null, 0, 50, null, false, false, null, false, null, null, false, null);
        var list = await repository.GetListAsync(filter, new(now, cutoff, null, null, null, null, false), Ct);
        var row = Assert.Single(list.Data);
        Assert.Equal(1, list.OverdueCount);
        Assert.Equal(allowed.Id, row.Id);
        Assert.True(row.CanManageFollowUp);
        Assert.False(row.CanChangeStatus);
        Assert.True(await documentAccess.CanCommitAsync("Deal", "ManageFollowUp", allowed.Id, Ct));
        Assert.False(await documentAccess.CanDealAsync(denied.Id, "ManageFollowUp", Ct));
        Assert.Null(await repository.GetDetailsAsync(denied.Id, cutoff, Ct));
        var details = Assert.IsType<OverdueDealDetails>(await repository.GetDetailsAsync(allowed.Id, cutoff, Ct));
        Assert.Equal(0, details.PreFactorCount);
        Assert.Equal(0m, details.PreFactorTotalAmount);
        Assert.False(await repository.HasOtherCreatorsAsync(employee.Id, cutoff, Ct));
        denied.FinancialStatus = DealFinancialStausEnum.تایید_نشده;
        await db.SaveChangesAsync(Ct);
        Assert.True(await repository.HasOtherCreatorsAsync(employee.Id, cutoff, Ct));
    }

    [TaxationSqlFact]
    public async Task SharedTaskStatusRequiresPermissionForEachAffectedTask()
    {
        await using var db = Open();
        var connection = new SqlConnectionStringBuilder(options.Extensions.OfType<RelationalOptionsExtension>().Single().ConnectionString);
        connection.InitialCatalog += "_Identity";
        await using var users = new UserContextDb(new DbContextOptionsBuilder<UserContextDb>()
            .UseSqlServer(connection.ConnectionString).Options);
        await users.Database.EnsureCreatedAsync(Ct);
        var employee = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        var entity = new AccessEntity { Key = "Carizo", DbContextName = "Fixture", ModelFullName = nameof(Carizo) };
        var view = new AccessPermission { AccessEntity = entity, Key = "View", SupportsScope = true };
        var status = new AccessPermission { AccessEntity = entity, Key = "ChangeStatus", SupportsScope = true };
        users.Add(employee);
        var change = new AccessUserPermission { UserId = employee.Id, AccessPermission = status, IsAllowed = true, Scope = AccessScopes.Own };
        var read = new AccessUserPermission { UserId = employee.Id, AccessPermission = view, IsAllowed = true, Scope = AccessScopes.All };
        users.AccessUserPermissions.AddRange(change, read);
        await users.SaveChangesAsync(Ct);

        var rootId = Guid.NewGuid();
        var own = new Carizo { Id = rootId, ShareTaskId = rootId, UserCreatorID = employee.Id, AssignUserId = employee.Id };
        var sibling = new Carizo { Id = Guid.NewGuid(), ShareTaskId = rootId, UserCreatorID = employee.Id, AssignUserId = Guid.NewGuid().ToString() };
        db.AddRange(own, sibling);
        await db.SaveChangesAsync(Ct);

        CarizoRepository Repository()
        {
            var scopes = new AccessScopeService(users);
            return new(db, new DocumentAccessService(new RuleSubject(employee.Id), scopes, db, new SalesDocumentAccess(scopes)), users);
        }

        var repository = Repository();
        var controls = await repository.GetCapabilitiesAsync([own, sibling], employee.Id, Ct);
        Assert.True(controls[own.Id].CanChangeStatus);
        Assert.False(controls[sibling.Id].CanChangeStatus);
        Assert.False(await repository.CanMutateSharedAsync(rootId, "ChangeStatus", Ct));
        change.Scope = AccessScopes.All;
        await users.SaveChangesAsync(Ct);
        Assert.True(await Repository().CanMutateSharedAsync(rootId, "ChangeStatus", Ct));
        Assert.False(await Repository().CanMutateSharedAsync(Guid.NewGuid(), "ChangeStatus", Ct));
        Assert.Contains((await Repository().GetCardChangesAsync(rootId, employee.Id, Ct)).Tasks, task => task.Id == own.Id);
        read.Scope = AccessScopes.Own;
        own.UserCreatorID = Guid.NewGuid().ToString();
        own.AssignUserId = own.UserCreatorID;
        sibling.AssignUserId = employee.Id;
        await users.SaveChangesAsync(Ct);
        await db.SaveChangesAsync(Ct);
        var shared = await Repository().GetCardChangesAsync(rootId, employee.Id, Ct);
        Assert.Empty(shared.Tasks);
        Assert.Contains((await Repository().GetCardChangesAsync(sibling.Id, employee.Id, Ct)).Tasks, task => task.Id == sibling.Id);

        var assign = new AccessUserPermission
        {
            UserId = employee.Id, IsAllowed = true, Scope = AccessScopes.Own,
            ConditionSettings = PermissionAssignmentStorage.Write(new(PermissionConditionMode.Custom,
                [new(PermissionConditionTarget.Record,
                    [new("carizo-task-type", nameof(TaskTypeEnum.تکی), PermissionConditionOperator.Equal)])])),
            AccessPermission = new() { AccessEntity = entity, Key = "Assign", SupportsScope = true }
        };
        users.AccessUserPermissions.Add(assign);
        var recordingEntity = new AccessEntity { Key = "CallRecording", DbContextName = "Fixture", ModelFullName = nameof(CallRecording) };
        users.AccessUserPermissions.Add(new()
        {
            UserId = employee.Id, IsAllowed = true, Scope = AccessScopes.Own,
            AccessPermission = new() { AccessEntity = recordingEntity, Key = "View", SupportsScope = true }
        });
        await users.SaveChangesAsync(Ct);
        var scopes = new AccessScopeService(users);
        var access = new DocumentAccessService(new RuleSubject(employee.Id), scopes, db, new SalesDocumentAccess(scopes));
        var proposedTask = new Carizo { UserCreatorID = employee.Id, AssignUserId = employee.Id, TaskType = TaskTypeEnum.تکی };
        Assert.True(await access.CanAccessProposedAsync(proposedTask, "Assign", Ct));
        proposedTask.TaskType = Enum.GetValues<TaskTypeEnum>().First(type => type != TaskTypeEnum.تکی);
        Assert.False(await access.CanAccessProposedAsync(proposedTask, "Assign", Ct));
        proposedTask.TaskType = TaskTypeEnum.تکی;
        proposedTask.EntityType = "Deal";
        proposedTask.EntityId = Guid.NewGuid();
        Assert.False(await access.CanAccessProposedAsync(proposedTask, "Assign", Ct));

        var permitted = await access.AllowedRecipientRecordsAsync("Carizo", [(employee.Id, rootId), (employee.Id, sibling.Id)], Ct);
        Assert.Equal((employee.Id, sibling.Id), Assert.Single(permitted));
        Assert.True(await access.CanRecipientViewProposedAsync(employee.Id, new CallRecording { DestinationUserId = employee.Id }, Ct));
        Assert.False(await access.CanRecipientViewProposedAsync(employee.Id, new CallRecording { DestinationUserId = Guid.NewGuid().ToString() }, Ct));
    }

    [TaxationSqlFact]
    public async Task PermissionRulesShareSqlScopeAndDenyInvalidDefinitions()
    {
        await using var db = Open();
        var connection = new SqlConnectionStringBuilder(options.Extensions.OfType<RelationalOptionsExtension>().Single().ConnectionString);
        connection.InitialCatalog += "_Identity"; // Removed with the isolated taxation fixture.
        var userOptions = new DbContextOptionsBuilder<UserContextDb>().UseSqlServer(connection.ConnectionString).Options;
        await using var users = new UserContextDb(userOptions);
        await users.Database.EnsureCreatedAsync(Ct);

        var person = Guid.NewGuid();
        var employee = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        var external = new AppUser { Id = Guid.NewGuid().ToString(), IsCustomer = true, PersonId = person };
        var denied = new AppUser { Id = Guid.NewGuid().ToString(), IsCustomer = true, PersonId = person };
        var ungranted = new AppUser { Id = Guid.NewGuid().ToString(), IsCustomer = true, PersonId = person };
        users.Users.AddRange(employee, external, denied, ungranted);

        void Register(string entityKey, params string[] actions)
        {
            var entity = new AccessEntity { Key = entityKey, DbContextName = "Fixture", ModelFullName = entityKey };
            foreach (var action in actions)
            {
                var permission = new AccessPermission { AccessEntity = entity, Key = action, SupportsScope = entityKey is "PreFactor" or "Factor" or "Customer" };
                users.AccessUserPermissions.Add(new() { UserId = employee.Id, AccessPermission = permission, IsAllowed = true, Scope = AccessScopes.All });
                if (action == "View" && entityKey is ("PreFactor" or "Factor" or "Customer"))
                {
                    users.AccessUserPermissions.Add(new() { UserId = external.Id, AccessPermission = permission, IsAllowed = true, Scope = AccessScopes.Own });
                    users.AccessUserPermissions.Add(new() { UserId = denied.Id, AccessPermission = permission, IsAllowed = false, Scope = AccessScopes.All });
                }
            }
        }

        Register("PreFactor", "View", "Create", "ChangeSalesExpert");
        Register("Factor", "View");
        Register("Deal", "View");
        Register("Customer", "View");
        Register("Dashboard", "View", "ViewReports");
        Register("Report", "View", "Create");
        Register("ASetting", "View", "ViewAccess", "ManageAccess");
        await users.SaveChangesAsync(Ct);

        // Simulate an existing Identity database for this migration in the isolated fixture.
        var migration = new AddAssignmentConditions();
        var generator = users.GetService<IMigrationsSqlGenerator>();
        foreach (var command in generator.Generate(migration.DownOperations).Concat(generator.Generate(migration.UpOperations)))
            await users.Database.ExecuteSqlRawAsync(command.CommandText, Ct);
        Assert.False(await users.AccessUserPermissions.AnyAsync(grant => grant.ConditionSettings != null, Ct));

        var closedDeal = new Deal { Id = Guid.NewGuid(), FinancialStatus = DealFinancialStausEnum.تایید_شده };
        var openRelatedDeal = new Deal { Id = Guid.NewGuid(), FinancialStatus = DealFinancialStausEnum.تایید_نشده };
        var own = new PreFactor { Id = Guid.NewGuid(), CustomerId = person, UserCreatorID = employee.Id, Deal = openRelatedDeal };
        var other = new PreFactor { Id = Guid.NewGuid(), CustomerId = Guid.NewGuid(), Deal = closedDeal, UserCreatorID = employee.Id };
        var invoice = new Factor { Id = Guid.NewGuid(), PfactorID = own.Id, CustomerId = person };
        var unrelatedInvoice = new Factor { Id = Guid.NewGuid(), PfactorID = other.Id, CustomerId = person };
        db.AddRange(own, other, invoice, unrelatedInvoice,
            new Customer { Id = person, CompanyName = "Linked customer" },
            new Customer { Id = other.CustomerId!.Value, CompanyName = "Other customer" });
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();

        EntityPolicyRegistry Policy(AppUser user, PermissionRuleCatalog? catalog = null)
        {
            var scopes = new AccessScopeService(users);
            return new(new AccessPolicyContext(new RuleSubject(user.Id), scopes, db), new SalesDocumentAccess(scopes), catalog);
        }

        var policies = Policy(employee);
        Assert.True(await policies.HasCapabilityAsync("Dashboard", "ViewReports", Ct));
        Assert.True(await policies.HasCapabilityAsync("PreFactor", "ChangeSalesExpert", Ct));
        Assert.True(await policies.CanAsync("PreFactor", "ChangeSalesExpert", own.Id, Ct));
        Assert.False(await policies.CanAsync("PreFactor", "ChangeSalesExpert", other.Id, Ct));
        Assert.False(await policies.AllowsAsync(other, "ChangeSalesExpert", Ct));
        Assert.Equal(own.Id, Assert.Single(await policies.AllowedIdsAsync("PreFactor", "ChangeSalesExpert", [own.Id, other.Id], Ct)));
        Assert.Equal(own.Id, Assert.Single(await (await policies.ApplyAsync(db.PreFactors.AsNoTracking(), "ChangeSalesExpert", Ct)).Select(row => row.Id).ToArrayAsync(Ct)));

        var portal = Policy(external);
        Assert.True(await portal.HasViewAsync("PreFactor", Ct));
        var externalScopes = new AccessScopeService(users);
        var externalDocuments = new DocumentAccessService(new RuleSubject(external.Id), externalScopes, db, new SalesDocumentAccess(externalScopes));
        var directory = new CustomerRepository(db, users, externalDocuments);
        Assert.Equal(person, Assert.Single(await directory.SearchOptionsAsync("customer", null, Ct)).Id);
        Assert.False(await externalDocuments.CanCustomerAsync(other.CustomerId!.Value, "View", Ct));
        Assert.Equal(own.Id, Assert.Single(await portal.AllowedIdsAsync("PreFactor", "View", [own.Id, other.Id], Ct)));
        Assert.Equal(own.Id, Assert.Single(await externalDocuments.AllowedMaterializedIdsAsync(new[] { own, other }, "View", Ct)));
        foreach (var user in new[] { denied, ungranted })
        {
            var noGrant = Policy(user);
            Assert.False(await noGrant.HasViewAsync("PreFactor", Ct));
            Assert.False(await noGrant.CanAsync("PreFactor", "View", own.Id, Ct));
            Assert.Empty(await noGrant.AllowedIdsAsync("Factor", "View", [invoice.Id], Ct));
        }

        var graph = PermissionRuleCatalog.Create();
        graph.RegisterRecordLink<Factor, PreFactor>("parent", row => row.PfactorID);
        graph.RegisterSubjectCondition(new("employee-required", PermissionConditionTarget.Subject, PermissionConditionInput.Boolean,
            [new("true", "Employee required")], [PermissionConditionOperator.Equal]), (snapshot, _) => snapshot.IsEmployee);
        graph.Add(new(new("Factor", "View"), [new(new("PreFactor", "ChangeSalesExpert"), PermissionDependencyKind.Record, "parent")],
            [new("employee-required", "true", PermissionConditionOperator.Equal)]));
        var chained = Policy(employee, graph);
        Assert.Equal(invoice.Id, Assert.Single(await chained.AllowedIdsAsync("Factor", "View", [invoice.Id, unrelatedInvoice.Id], Ct)));

        foreach (var dependency in new[]
        {
            new PermissionDependency(new("Factor", "View"), PermissionDependencyKind.Record),
            new PermissionDependency(new("PreFactor", "Unknown"), PermissionDependencyKind.AnyScope),
            new PermissionDependency(new("PreFactor", "View"), PermissionDependencyKind.Record, "unregistered-link")
        })
        {
            var invalid = PermissionRuleCatalog.Create();
            invalid.Add(new(new("Factor", "View"), [dependency], []));
            var invalidPolicy = Policy(employee, invalid);
            Assert.False(await invalidPolicy.HasViewAsync("Factor", Ct));
            Assert.False(await invalidPolicy.CanAsync("Factor", "View", invoice.Id, Ct));
        }

        var badValue = PermissionRuleCatalog.Create();
        badValue.Add(new(new("PreFactor", "View"), [], [new("related-deal-financial-status", "bad-value", PermissionConditionOperator.NotEqual)]));
        Assert.Empty(await Policy(employee, badValue).AllowedIdsAsync("PreFactor", "View", [own.Id], Ct));

        var defaults = PermissionRuleCatalog.Create();
        const string dealStatus = "related-deal-financial-status";
        const string approved = nameof(DealFinancialStausEnum.تایید_شده);
        var openOnly = new PermissionCondition(dealStatus, approved, PermissionConditionOperator.NotEqual);
        var closedOnly = openOnly with { Operator = PermissionConditionOperator.Equal };
        defaults.RegisterSubjectCondition(new("employee-required", PermissionConditionTarget.Subject, PermissionConditionInput.Boolean,
            [new("true", "Employee required")], [PermissionConditionOperator.Equal]), (snapshot, _) => snapshot.IsEmployee);
        var employeeRequired = new PermissionCondition("employee-required", "true", PermissionConditionOperator.Equal);
        defaults.Add(new(new("PreFactor", "View"), [], [employeeRequired],
            [new(PermissionConditionTarget.Record, [openOnly, closedOnly]), new(PermissionConditionTarget.Record, [openOnly])]));
        var defaultPolicy = Policy(employee, defaults);
        Assert.True(await defaultPolicy.HasViewAsync("PreFactor", Ct));
        Assert.True(await defaultPolicy.CanAsync("PreFactor", "View", own.Id, Ct));
        Assert.False(await defaultPolicy.AllowsAsync(other, "View", Ct));
        Assert.Equal(own.Id, Assert.Single(await defaultPolicy.AllowedIdsAsync("PreFactor", "View", [own.Id, other.Id], Ct)));
        Assert.Equal(own.Id, Assert.Single(await (await defaultPolicy.ApplyAsync(db.PreFactors.AsNoTracking(), "View", Ct))
            .Select(row => row.Id).ToArrayAsync(Ct)));
        Assert.False(await Policy(external, defaults).HasViewAsync("PreFactor", Ct));

        var invalidTarget = PermissionRuleCatalog.Create();
        invalidTarget.Add(new(new("PreFactor", "View"), [], [], [new(PermissionConditionTarget.Subject, [openOnly])]));
        Assert.False(await Policy(employee, invalidTarget).HasViewAsync("PreFactor", Ct));
        Assert.Empty(await Policy(employee, invalidTarget).AllowedIdsAsync("PreFactor", "View", [own.Id], Ct));

        await users.AccessUserPermissions.Where(g => g.UserId == employee.Id && g.AccessPermission.AccessEntity.Key == "Report")
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.IsAllowed, false), Ct);
        Assert.False(await Policy(employee).HasCapabilityAsync("Dashboard", "ViewReports", Ct));

        var conditionedUser = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        var wide = new IdentityRole("Fixture wide") { Id = Guid.NewGuid().ToString() };
        var ownRole = new IdentityRole("Fixture own") { Id = Guid.NewGuid().ToString() };
        users.AddRange(conditionedUser, wide, ownRole);
        users.UserRoles.AddRange(new IdentityUserRole<string> { UserId = conditionedUser.Id, RoleId = wide.Id },
            new IdentityUserRole<string> { UserId = conditionedUser.Id, RoleId = ownRole.Id });
        await users.SaveChangesAsync(Ct);
        var mine = new PreFactor { Id = Guid.NewGuid(), CustomerId = person, DealId = closedDeal.Id, UserCreatorID = conditionedUser.Id };
        var noRelatedDeal = new PreFactor { Id = Guid.NewGuid(), CustomerId = person, UserCreatorID = employee.Id };
        db.PreFactors.AddRange(mine, noRelatedDeal);
        await db.SaveChangesAsync(Ct);
        var view = await users.AccessPermissions.SingleAsync(p => p.AccessEntity.Key == "PreFactor" && p.Key == "View", Ct);
        var writer = new AccessCatalogRepository(users, null!, new AccessScopeService(users), new RuleSubject(employee.Id),
            new AccessHistoryService(users, new UpperInvariantLookupNormalizer(), db), db);

        async Task<PermissionGrantWriteResult> Save(string kind, string target, byte scope, bool? allowed,
            PermissionAssignmentConditions? config, string[]? selected = null)
        {
            var listing = (await writer.PermissionAssignmentsAsync(view.Id, null, "all", 1, Ct))!;
            var revision = kind == "role" ? listing.Roles.Single(row => row.Id == target).Revision :
                listing.Users.Single(row => row.Id == target).Revision;
            return await writer.SavePermissionGrantAsync(new(view.Id, kind, target, revision, allowed, scope, selected ?? [], config), Ct);
        }

        var empty = await Save("role", wide.Id, AccessScopes.All, null, new(PermissionConditionMode.Custom));
        Assert.False(empty.Success);
        Assert.False((await Save("role", wide.Id, AccessScopes.All, null,
            new(PermissionConditionMode.Custom, [new(PermissionConditionTarget.Record,
                [new("expert-reassignment-open", "true", PermissionConditionOperator.Equal)])]))).Success);
        Assert.True((await Save("role", wide.Id, AccessScopes.All, null,
            new(PermissionConditionMode.Custom, [new(PermissionConditionTarget.Record, [openOnly])]))).Success);
        Assert.True((await Save("role", ownRole.Id, AccessScopes.Own, null, new(PermissionConditionMode.None))).Success);
        Assert.True(await users.AccessHistoryEntries.AnyAsync(entry => entry.Action == "SavePermissionGrant" &&
            entry.AfterJson != null && entry.AfterJson.Contains("ConditionSettings"), Ct));
        var downgradeGuard = generator.Generate(migration.DownOperations).First();
        await Assert.ThrowsAsync<SqlException>(() => users.Database.ExecuteSqlRawAsync(downgradeGuard.CommandText, Ct));
        var mixed = Policy(conditionedUser);
        Assert.True(await mixed.HasViewAsync("PreFactor", Ct));
        Assert.False(await mixed.HasAsync("PreFactor", "View", Ct));
        Assert.True(await mixed.CanAsync("PreFactor", "View", mine.Id, Ct));
        Assert.False(await mixed.CanAsync("PreFactor", "View", other.Id, Ct));
        Assert.False(await mixed.CanAsync("PreFactor", "View", noRelatedDeal.Id, Ct));
        Assert.False(await mixed.AllowsAsync(other, "View", Ct));
        var visible = await mixed.AllowedIdsAsync("PreFactor", "View", [own.Id, other.Id, mine.Id], Ct);
        Assert.True(visible.SetEquals(await mixed.AllowedMaterializedIdsAsync(new[] { own, other, mine }, "View", Ct)));
        Assert.True(visible.SetEquals([mine.Id, own.Id]));
        var sqlIds = await (await mixed.ApplyAsync(db.PreFactors.AsNoTracking(), "View", Ct)).Select(row => row.Id).ToArrayAsync(Ct);
        Assert.True(visible.SetEquals(sqlIds));
        Assert.True(await Policy(conditionedUser, defaults).CanAsync("PreFactor", "View", mine.Id, Ct));

        var reassignment = await users.AccessPermissions.SingleAsync(p => p.AccessEntity.Key == "PreFactor" && p.Key == "ChangeSalesExpert", Ct);
        users.AccessRolePermissions.Add(new() { RoleId = wide.Id, Scope = AccessScopes.All, AccessPermissionId = reassignment.Id });
        await users.SaveChangesAsync(Ct);
        var withDependency = Policy(conditionedUser);
        Assert.True(await withDependency.CanAsync("PreFactor", "ChangeSalesExpert", own.Id, Ct));
        Assert.False(await withDependency.CanAsync("PreFactor", "ChangeSalesExpert", mine.Id, Ct));
        Assert.False(await withDependency.CanAsync("PreFactor", "ChangeSalesExpert", other.Id, Ct));

        var before = new AccessScopeService(users);
        await before.GetSnapshotAsync(conditionedUser.Id, Ct);
        Assert.True((await Save("user", conditionedUser.Id, AccessScopes.Own, true,
            new(PermissionConditionMode.Custom, [new(PermissionConditionTarget.Record, [openOnly])]))).Success);
        Assert.False(await before.IsSnapshotCurrentAsync(conditionedUser.Id, Ct));
        Assert.Empty(await Policy(conditionedUser).AllowedIdsAsync("PreFactor", "View", [own.Id, mine.Id], Ct));
        var personalOpen = new PreFactor { Id = Guid.NewGuid(), CustomerId = person, DealId = openRelatedDeal.Id,
            UserCreatorID = conditionedUser.Id };
        db.PreFactors.Add(personalOpen);
        await db.SaveChangesAsync(Ct);
        Assert.True((await Save("user", conditionedUser.Id, AccessScopes.AllExceptSelectedUsers, true,
            new(PermissionConditionMode.Custom, [new(PermissionConditionTarget.Record, [openOnly])]), [employee.Id])).Success);
        Assert.Equal(personalOpen.Id, Assert.Single(await Policy(conditionedUser)
            .AllowedIdsAsync("PreFactor", "View", [own.Id, mine.Id, personalOpen.Id], Ct)));
        Assert.True((await Save("user", conditionedUser.Id, AccessScopes.None, false, null)).Success);
        Assert.False(await Policy(conditionedUser).HasViewAsync("PreFactor", Ct));

        var managementView = await users.AccessPermissions.SingleAsync(p => p.AccessEntity.Key == "ASetting" && p.Key == "View", Ct);
        async Task<PermissionGrantWriteResult> SaveSubject(string type)
        {
            var listing = (await writer.PermissionAssignmentsAsync(managementView.Id, null, "all", 1, Ct))!;
            var metadata = Assert.Single(listing.ConditionTypes!, descriptor => descriptor.Key == "account-type");
            Assert.Equal(PermissionConditionTarget.Subject, metadata.Target);
            return await writer.SavePermissionGrantAsync(new(managementView.Id, "user", conditionedUser.Id,
                listing.Users.Single(row => row.Id == conditionedUser.Id).Revision, true, AccessScopes.All, [],
                new(PermissionConditionMode.Custom, [new(PermissionConditionTarget.Subject,
                    [new(metadata.Key, type, PermissionConditionOperator.Equal)])])), Ct);
        }

        Assert.True((await SaveSubject("external-customer")).Success);
        Assert.False(await Policy(conditionedUser).HasAsync("ASetting", "View", Ct));
        Assert.Equal(AccessScopes.None, await new AccessScopeService(users)
            .GetEffectiveScopeAsync(conditionedUser.Id, "ASetting.View", Ct));
        Assert.True((await SaveSubject("employee")).Success);
        Assert.True(await Policy(conditionedUser).HasAsync("ASetting", "View", Ct));
        Assert.Equal(AccessScopes.All, await new AccessScopeService(users)
            .GetEffectiveScopeAsync(conditionedUser.Id, "ASetting.View", Ct));

        DealController DealPage(AppUser actor)
        {
            var scopes = new AccessScopeService(users);
            return new DealController(db, null!, null!, null!, null!, users, null!,
                new DocumentAccessService(new RuleSubject(actor.Id), scopes, db, new SalesDocumentAccess(scopes)));
        }

        var openDeal = new Deal { Id = Guid.NewGuid(), CustomerId = person, UserCreatorID = employee.Id };
        db.Deals.Add(openDeal);
        await db.SaveChangesAsync(Ct);
        var openResult = Assert.IsType<OkObjectResult>(await DealPage(employee).GetRelatedDocumentCapabilities(openDeal.Id, Ct));
        var creation = Assert.IsType<DealDocumentCreationAccess>(openResult.Value);
        Assert.True(creation.CanCreatePreFactor);
        Assert.False(creation.CanCreateReport);
        var closedResult = Assert.IsType<OkObjectResult>(await DealPage(employee).GetRelatedDocumentCapabilities(closedDeal.Id, Ct));
        Assert.False(Assert.IsType<DealDocumentCreationAccess>(closedResult.Value).CanCreatePreFactor);
        Assert.IsType<ForbidResult>(await DealPage(conditionedUser).GetRelatedDocumentCapabilities(openDeal.Id, Ct));
    }

    [TaxationSqlFact]
    public async Task AttachmentRulesIntersectParentAndOwnScopeWithoutPreFactorEdit()
    {
        await using var db = Open();
        var connection = new SqlConnectionStringBuilder(options.Extensions.OfType<RelationalOptionsExtension>().Single().ConnectionString);
        connection.InitialCatalog += "_Identity";
        await using var users = new UserContextDb(new DbContextOptionsBuilder<UserContextDb>().UseSqlServer(connection.ConnectionString).Options);
        await users.Database.EnsureCreatedAsync(Ct);
        var actor = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        var other = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        users.Users.AddRange(actor, other);

        var parentEntity = new AccessEntity { Key = "PreFactor", DbContextName = "Fixture", ModelFullName = nameof(PreFactor) };
        var attachments = new AccessEntity { Key = "Attachment", DbContextName = "Fixture", ModelFullName = nameof(Attachment) };
        var parentView = new AccessPermission { AccessEntity = parentEntity, Key = "View", SupportsScope = true };
        var view = new AccessPermission { AccessEntity = attachments, Key = "View_AcceptedCusPreFactor", SupportsScope = true };
        var create = new AccessPermission { AccessEntity = attachments, Key = "Create_AcceptedCusPreFactor", SupportsScope = true };
        var delete = new AccessPermission { AccessEntity = attachments, Key = "Delete_AcceptedCusPreFactor", SupportsScope = true };
        var customerUploadView = new AccessPermission { AccessEntity = attachments, Key = "View_UploadCustomerPf", SupportsScope = true };
        var legacyView = new AccessPermission { AccessEntity = attachments, Key = "View", SupportsScope = true };
        var condition = PermissionAssignmentStorage.Write(new(PermissionConditionMode.Custom,
            [new(PermissionConditionTarget.Record,
                [new("attachment-parent", "PreFactor", PermissionConditionOperator.Equal),
                 new("attachment-type", nameof(_AttachType.AcceptedCusPreFactor), PermissionConditionOperator.Equal)])]));
        users.AccessUserPermissions.AddRange(
            new() { UserId = actor.Id, AccessPermission = parentView, IsAllowed = true, Scope = AccessScopes.Own },
            new() { UserId = actor.Id, AccessPermission = view, IsAllowed = true, Scope = AccessScopes.All, ConditionSettings = condition },
            new() { UserId = actor.Id, AccessPermission = create, IsAllowed = true, Scope = AccessScopes.Own },
            new() { UserId = actor.Id, AccessPermission = delete, IsAllowed = true, Scope = AccessScopes.Own },
            new() { UserId = actor.Id, AccessPermission = legacyView, IsAllowed = true, Scope = AccessScopes.All },
            new() { UserId = other.Id, AccessPermission = parentView, IsAllowed = true, Scope = AccessScopes.All },
            new() { UserId = other.Id, AccessPermission = customerUploadView, IsAllowed = true, Scope = AccessScopes.All },
            new() { UserId = other.Id, AccessPermission = view, IsAllowed = false, Scope = AccessScopes.All });
        await users.SaveChangesAsync(Ct);

        var ownParent = new PreFactor { Id = Guid.NewGuid(), UserCreatorID = actor.Id, Pftype = 2 };
        var otherParent = new PreFactor { Id = Guid.NewGuid(), UserCreatorID = other.Id, Pftype = 2 };
        var ownFile = new Attachment { Id = Guid.NewGuid(), EntityId = ownParent.Id, UserCreatorID = actor.Id,
            _AttachType = _AttachType.AcceptedCusPreFactor, Url = "/Uploaded/AcceptedPreFactorImg/test-own.pdf" };
        var otherFile = new Attachment { Id = Guid.NewGuid(), EntityId = ownParent.Id, UserCreatorID = other.Id,
            _AttachType = _AttachType.AcceptedCusPreFactor };
        var hiddenFile = new Attachment { Id = Guid.NewGuid(), EntityId = otherParent.Id, UserCreatorID = actor.Id,
            _AttachType = _AttachType.AcceptedCusPreFactor };
        var wrongType = new Attachment { Id = Guid.NewGuid(), EntityId = ownParent.Id, UserCreatorID = actor.Id,
            _AttachType = _AttachType.UploadCustomerPf };
        db.AddRange(ownParent, otherParent, ownFile, otherFile, hiddenFile, wrongType);
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();

        DocumentAccessService Access(AppUser user)
        {
            var scopes = new AccessScopeService(users);
            return new(new RuleSubject(user.Id), scopes, db, new SalesDocumentAccess(scopes));
        }
        var access = Access(actor);
        Assert.False(await access.CanAsync("PreFactor", "Edit", ownParent.Id, Ct));
        var proposed = new Attachment { Id = Guid.Empty, EntityId = ownParent.Id, UserCreatorID = actor.Id,
            _AttachType = _AttachType.AcceptedCusPreFactor };
        Assert.True(await access.CanCreateAsync(proposed, Ct));
        proposed.EntityId = otherParent.Id;
        Assert.False(await access.CanCreateAsync(proposed, Ct));
        proposed.EntityId = ownParent.Id;
        proposed._AttachType = _AttachType.UploadCustomerPf;
        Assert.True(await access.CanCreateAsync(proposed, Ct));
        proposed._AttachType = _AttachType.AcceptedCusPreFactor;
        proposed.UserCreatorID = other.Id;
        Assert.False(await access.CanCreateAsync(proposed, Ct));

        Guid[] ids = [ownFile.Id, otherFile.Id, hiddenFile.Id, wrongType.Id];
        var visible = await access.AllowedIdsAsync("Attachment", "View", ids, Ct);
        Assert.True(visible.SetEquals([ownFile.Id, otherFile.Id, wrongType.Id]));
        var cards = new CRM.Infrastructures.Sql.PreFactors.Repositories.PreFactorCardReadRepository(db, access, null!, null!);
        var details = await cards.GetAsync([ownParent.Id, otherParent.Id], false, Ct);
        Assert.Equal(2, details[ownParent.Id].AttachmentCount);
        Assert.False(details.ContainsKey(otherParent.Id));
        var deniedCards = new CRM.Infrastructures.Sql.PreFactors.Repositories.PreFactorCardReadRepository(db, Access(other), null!, null!);
        Assert.Equal(0, (await deniedCards.GetAsync([ownParent.Id], false, Ct))[ownParent.Id].AttachmentCount);
        Assert.True((await access.AllowedIdsAsync("Attachment", "Delete", ids, Ct)).SetEquals([ownFile.Id, otherFile.Id, wrongType.Id]));
        Assert.True(await access.CanReadAttachmentPathAsync(ownFile.Url, Ct));
        Assert.False(await Access(other).CanReadAttachmentPathAsync(ownFile.Url, Ct));
        Assert.False(await Access(other).CanAsync("Attachment", "View", ownFile.Id, Ct));
        Assert.True(await Access(other).CanAsync("Attachment", "View", wrongType.Id, Ct));
        Assert.False(await Access(other).CanAsync("Attachment", "Delete", wrongType.Id, Ct));
        Assert.False(await Access(other).CanAsync("Attachment", "View_UploadCustomerPf", wrongType.Id, Ct));
        Assert.False(await Access(other).HasAnyAsync("Attachment", "View_UploadCustomerPf", Ct));
        Assert.False(await Access(other).HasCapabilityAsync("Attachment", "View_UploadCustomerPf", Ct));
        Assert.True(await Access(other).HasViewAsync("Attachment", Ct));

        var changes = await access.PrepareAttachmentChangesAsync(ownParent.Id, _AttachType.AcceptedCusPreFactor,
            [new Attachment { File = [1, 2, 3], Filename = "test.pdf", fileExten = "pdf", EntityId = otherParent.Id,
                UserCreatorID = other.Id }], "Fixture actor", Ct);
        var canonical = Assert.Single(changes!);
        Assert.Equal(actor.Id, canonical.UserCreatorID);
        Assert.Equal(ownParent.Id, canonical.EntityId);
        Assert.Null(await access.PrepareAttachmentChangesAsync(otherParent.Id, _AttachType.AcceptedCusPreFactor,
            [new Attachment { Id = ownFile.Id, IsDeleted = true }], "Fixture actor", Ct));
        Assert.Equal(otherFile.Id, Assert.Single((await access.PrepareAttachmentChangesAsync(ownParent.Id, _AttachType.AcceptedCusPreFactor,
            [new Attachment { Id = otherFile.Id, IsDeleted = true }], "Fixture actor", Ct))!).Id);
        Assert.Null(await access.PrepareAttachmentChangesAsync(ownParent.Id, _AttachType.AcceptedCusPreFactor,
            [new Attachment { Id = hiddenFile.Id }], "Fixture actor", Ct));
        Assert.Null(await access.PrepareAttachmentChangesAsync(ownParent.Id, _AttachType.AcceptedCusPreFactor,
            [new Attachment { Id = wrongType.Id }], "Fixture actor", Ct));

        // With wider parent visibility, Own Create still uses the parent owner.
        // Own Delete accepts either creator, but never a file owned by neither.
        var parentGrant = await users.AccessUserPermissions.SingleAsync(
            grant => grant.UserId == actor.Id && grant.AccessPermissionId == parentView.Id, Ct);
        parentGrant.Scope = AccessScopes.All;
        await users.SaveChangesAsync(Ct);
        var neitherFile = new Attachment { Id = Guid.NewGuid(), EntityId = otherParent.Id,
            UserCreatorID = other.Id, _AttachType = _AttachType.AcceptedCusPreFactor };
        db.Attachments.Add(neitherFile);
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();
        var widerAccess = Access(actor);
        var ownProposal = new Attachment { EntityId = ownParent.Id, UserCreatorID = actor.Id,
            _AttachType = _AttachType.AcceptedCusPreFactor };
        Assert.True(await widerAccess.CanCreateAsync(ownProposal, Ct));
        ownProposal.EntityId = otherParent.Id;
        Assert.False(await widerAccess.CanCreateAsync(ownProposal, Ct));
        Assert.True(await widerAccess.CanAsync("Attachment", "View", hiddenFile.Id, Ct));
        Assert.True(await widerAccess.CanAsync("Attachment", "Delete", hiddenFile.Id, Ct));
        Assert.True(await widerAccess.CanAsync("Attachment", "Delete", otherFile.Id, Ct));
        Assert.False(await widerAccess.CanAsync("Attachment", "Delete", neitherFile.Id, Ct));
    }

    [TaxationSqlFact]
    public async Task ChatAttachmentBinaryGrantsKeepConversationAndMessageOwnership()
    {
        await using var db = Open();
        var connection = new SqlConnectionStringBuilder(options.Extensions.OfType<RelationalOptionsExtension>().Single().ConnectionString);
        connection.InitialCatalog += "_Identity";
        await using var users = new UserContextDb(new DbContextOptionsBuilder<UserContextDb>().UseSqlServer(connection.ConnectionString).Options);
        await users.Database.EnsureCreatedAsync(Ct);
        var actor = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        var other = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        var stranger = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        users.Users.AddRange(actor, other, stranger);
        var chatEntity = new AccessEntity { Key = "Chat", DbContextName = "Fixture", ModelFullName = "Chat" };
        var attachmentEntity = new AccessEntity { Key = "Attachment", DbContextName = "Fixture", ModelFullName = nameof(Attachment) };
        var grants = new[] {
            new AccessPermission { AccessEntity = chatEntity, Key = "View", SupportsScope = false },
            new AccessPermission { AccessEntity = attachmentEntity, Key = "View_Chat", SupportsScope = false },
            new AccessPermission { AccessEntity = attachmentEntity, Key = "Create_Chat", SupportsScope = false },
            new AccessPermission { AccessEntity = attachmentEntity, Key = "Delete_Chat", SupportsScope = false }
        };
        foreach (var user in new[] { actor, other, stranger })
            foreach (var grant in grants)
                users.AccessUserPermissions.Add(new() { UserId = user.Id, AccessPermission = grant,
                    IsAllowed = true, Scope = AccessScopes.All });
        await users.SaveChangesAsync(Ct);

        var thread = new CRM.Core.Domain.Chats.Entities.MainChat { Id = Guid.NewGuid(), FromUserId = actor.Id, ToUserId = other.Id };
        var own = new CRM.Core.Domain.Chats.Entities.Chat { Id = Guid.NewGuid(), MainChatId = thread.Id, UserCreatorID = actor.Id };
        var received = new CRM.Core.Domain.Chats.Entities.Chat { Id = Guid.NewGuid(), MainChatId = thread.Id, UserCreatorID = other.Id };
        var sentFile = new Attachment { Id = Guid.NewGuid(), EntityId = own.Id, UserCreatorID = actor.Id, _AttachType = _AttachType.Chat };
        var receivedFile = new Attachment { Id = Guid.NewGuid(), EntityId = received.Id, UserCreatorID = other.Id, _AttachType = _AttachType.Chat };
        db.AddRange(thread, own, received, sentFile, receivedFile);
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();
        DocumentAccessService Access(AppUser user)
        {
            var scopes = new AccessScopeService(users);
            return new(new RuleSubject(user.Id), scopes, db, new SalesDocumentAccess(scopes));
        }

        var access = Access(actor);
        Assert.True(await access.CanAsync("Attachment", "View", sentFile.Id, Ct));
        Assert.True(await access.CanAsync("Attachment", "View", receivedFile.Id, Ct));
        Assert.True(await access.CanAsync("Attachment", "Delete", sentFile.Id, Ct));
        Assert.False(await access.CanAsync("Attachment", "Delete", receivedFile.Id, Ct));
        Assert.False(await Access(stranger).CanAsync("Attachment", "View", sentFile.Id, Ct));
        Assert.False(await Access(stranger).CanAsync("Attachment", "Delete", sentFile.Id, Ct));
        var proposed = new Attachment { EntityId = own.Id, UserCreatorID = actor.Id, _AttachType = _AttachType.Chat };
        Assert.True(await access.CanCreateAsync(proposed, Ct));
        proposed.EntityId = received.Id;
        Assert.False(await access.CanCreateAsync(proposed, Ct));
        var deny = await users.AccessUserPermissions.SingleAsync(
            grant => grant.UserId == actor.Id && grant.AccessPermissionId == grants[1].Id, Ct);
        deny.IsAllowed = false;
        deny.Scope = AccessScopes.None;
        await users.SaveChangesAsync(Ct);
        Assert.False(await Access(actor).CanAsync("Attachment", "View", sentFile.Id, Ct));
        Assert.False(await Access(actor).CanAsync("Attachment", "Delete", sentFile.Id, Ct));
    }

    [TaxationSqlFact]
    public async Task RelatedOrdersInheritParentReadButNotMutationScopeAndFinancialLockIsMandatory()
    {
        await using var db = Open();
        var connection = new SqlConnectionStringBuilder(options.Extensions.OfType<RelationalOptionsExtension>().Single().ConnectionString);
        connection.InitialCatalog += "_Identity";
        await using var users = new UserContextDb(new DbContextOptionsBuilder<UserContextDb>().UseSqlServer(connection.ConnectionString).Options);
        await users.Database.EnsureCreatedAsync(Ct);
        var actor = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        var other = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        users.Users.AddRange(actor, other);
        var parents = new AccessEntity { Key = "PreFactor", DbContextName = "Fixture", ModelFullName = nameof(PreFactor) };
        var orders = new AccessEntity { Key = "OrderHead", DbContextName = "Fixture", ModelFullName = "OrderHead" };
        var parentView = new AccessPermission { AccessEntity = parents, Key = "View", SupportsScope = true };
        var orderView = new AccessPermission { AccessEntity = orders, Key = "View", SupportsScope = true };
        users.AccessUserPermissions.AddRange(
            new() { UserId = actor.Id, AccessPermission = parentView, IsAllowed = true, Scope = AccessScopes.Own },
            new() { UserId = actor.Id, AccessPermission = orderView, IsAllowed = true, Scope = AccessScopes.Own },
            new() { UserId = other.Id, AccessPermission = parentView, IsAllowed = true, Scope = AccessScopes.All },
            new() { UserId = other.Id, AccessPermission = orderView, IsAllowed = false, Scope = AccessScopes.All });
        foreach (var action in new[] { "Edit", "Delete", "ChangeStatus" })
            users.AccessUserPermissions.Add(new() { UserId = actor.Id, IsAllowed = true, Scope = AccessScopes.All,
                AccessPermission = new() { AccessEntity = orders, Key = action, SupportsScope = true } });
        await users.SaveChangesAsync(Ct);

        var closedDeal = new Deal { Id = Guid.NewGuid(), FinancialStatus = DealFinancialStausEnum.تایید_شده };
        var ownParent = new PreFactor { Id = Guid.NewGuid(), UserCreatorID = actor.Id, Pftype = 7 };
        var otherParent = new PreFactor { Id = Guid.NewGuid(), UserCreatorID = other.Id, Pftype = 6 };
        var lockedParent = new PreFactor { Id = Guid.NewGuid(), UserCreatorID = actor.Id, Deal = closedDeal, Pftype = 6 };
        var own = new CRM.Core.Domain.Orders.Entities.OrderHead { Id = Guid.NewGuid(), Prefactor = ownParent.Id, UserCreatorID = actor.Id };
        var related = new CRM.Core.Domain.Orders.Entities.OrderHead { Id = Guid.NewGuid(), Prefactor = ownParent.Id, UserCreatorID = other.Id };
        var hidden = new CRM.Core.Domain.Orders.Entities.OrderHead { Id = Guid.NewGuid(), Prefactor = otherParent.Id, UserCreatorID = actor.Id };
        var locked = new CRM.Core.Domain.Orders.Entities.OrderHead { Id = Guid.NewGuid(), Prefactor = lockedParent.Id, UserCreatorID = actor.Id };
        var directlyLocked = new CRM.Core.Domain.Orders.Entities.OrderHead { Id = Guid.NewGuid(), Deal = closedDeal, Prefactor = ownParent.Id, UserCreatorID = actor.Id };
        db.AddRange(ownParent, otherParent, lockedParent, own, related, hidden, locked, directlyLocked);
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();
        DocumentAccessService Access(AppUser user)
        {
            var scopes = new AccessScopeService(users);
            return new(new RuleSubject(user.Id), scopes, db, new SalesDocumentAccess(scopes));
        }
        var access = Access(actor);
        var source = db.OrderHeads.AsNoTracking();
        var linked = await access.ApplyPreFactorRelatedViewAsync(source, Ct);
        Assert.True((await linked.Select(h => h.Id).ToListAsync(Ct)).ToHashSet().SetEquals([own.Id, related.Id, locked.Id, directlyLocked.Id]));
        Assert.False(await (await Access(other).ApplyPreFactorRelatedViewAsync(source, Ct)).AnyAsync(Ct));
        Assert.False(await access.CanAsync("OrderHead", "View", related.Id, Ct));
        Assert.True(await access.CanAsync("OrderHead", "View", hidden.Id, Ct));
        Assert.True(await access.CanAsync("OrderHead", "View", locked.Id, Ct));
        foreach (var action in new[] { "Edit", "Delete", "ChangeStatus" })
        {
            Assert.True(await access.CanAsync("OrderHead", action, own.Id, Ct));
            Assert.False(await access.CanAsync("OrderHead", action, related.Id, Ct));
            Assert.False(await access.CanAsync("OrderHead", action, locked.Id, Ct));
            Assert.False(await access.CanAsync("OrderHead", action, directlyLocked.Id, Ct));
            Assert.False(await access.AllowsRowAsync(locked, action, Ct));
        }
    }

    [TaxationSqlFact]
    public async Task AccountancyEditDeleteShareDefaultWorkflowConditionsAndIndependentGrants()
    {
        await using var db = Open();
        var connection = new SqlConnectionStringBuilder(options.Extensions.OfType<RelationalOptionsExtension>().Single().ConnectionString);
        connection.InitialCatalog += "_Identity";
        await using var users = new UserContextDb(new DbContextOptionsBuilder<UserContextDb>().UseSqlServer(connection.ConnectionString).Options);
        await users.Database.EnsureCreatedAsync(Ct);
        var actor = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        var overrideActor = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        users.Users.AddRange(actor, overrideActor);
        var entity = new AccessEntity { Key = "Accountancy", DbContextName = "Fixture", ModelFullName = nameof(Accountancy) };
        foreach (var action in new[] { "View", "Edit", "Delete" })
        {
            var permission = new AccessPermission { AccessEntity = entity, Key = action, SupportsScope = true };
            users.AccessUserPermissions.Add(new() { UserId = actor.Id, AccessPermission = permission, IsAllowed = true, Scope = AccessScopes.All });
            if (action != "Delete")
                users.AccessUserPermissions.Add(new() { UserId = overrideActor.Id, AccessPermission = permission, IsAllowed = true,
                    Scope = action == "Edit" ? AccessScopes.Own : AccessScopes.All,
                    ConditionSettings = action == "Edit"
                        ? PermissionAssignmentStorage.Write(new(PermissionConditionMode.None)) : null });
        }
        await users.SaveChangesAsync(Ct);

        var initial = new Accountancy { Id = Guid.NewGuid(), Status = AccStatusEnum.ثبت_اولیه, UserCreatorID = actor.Id };
        var rejected = new Accountancy { Id = Guid.NewGuid(), Status = AccStatusEnum.رد_شده, UserCreatorID = actor.Id };
        var pending = new Accountancy { Id = Guid.NewGuid(), Status = AccStatusEnum.در_دست_تایید, UserCreatorID = overrideActor.Id };
        var approved = new Accountancy { Id = Guid.NewGuid(), Status = AccStatusEnum.تایید_شده, UserCreatorID = actor.Id };
        var settled = new Accountancy { Id = Guid.NewGuid(), Status = AccStatusEnum.ثبت_اولیه, Vosoled = true };
        var first = new Accountancy { Id = Guid.NewGuid(), Status = AccStatusEnum.ثبت_اولیه, FirstAcc = true };
        var closedDeal = new Deal { Id = Guid.NewGuid(), FinancialStatus = DealFinancialStausEnum.تایید_شده };
        var closed = new Accountancy { Id = Guid.NewGuid(), Status = AccStatusEnum.ثبت_اولیه, Deal = closedDeal, UserCreatorID = actor.Id };
        db.AddRange(initial, rejected, pending, approved, settled, first, closed);
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();
        DocumentAccessService Access(AppUser user)
        {
            var scopes = new AccessScopeService(users);
            return new(new RuleSubject(user.Id), scopes, db, new SalesDocumentAccess(scopes));
        }
        var access = Access(actor);
        Guid[] ids = [initial.Id, rejected.Id, pending.Id, approved.Id, settled.Id, first.Id, closed.Id];
        foreach (var action in new[] { "Edit", "Delete" })
        {
            Assert.True((await access.AllowedIdsAsync("Accountancy", action, ids, Ct)).SetEquals([initial.Id, rejected.Id]));
            Assert.False(await access.CanAsync("Accountancy", action, pending.Id, Ct));
            Assert.False(await access.CanAsync("Accountancy", action, closed.Id, Ct));
        }
        // Payment attachments inherit the exact accountancy record access without
        // any independent Attachment or additional PreFactor grant.
        var parent = new PreFactor { Id = Guid.NewGuid(), UserCreatorID = actor.Id };
        db.PreFactors.Add(parent);
        initial.pfid = parent.Id;
        db.Accountancies.Update(initial);
        var paymentFile = new Attachment { Id = Guid.NewGuid(), EntityId = initial.Id, _AttachType = _AttachType.DocPayPreFactor };
        var closedFile = new Attachment { Id = Guid.NewGuid(), EntityId = closed.Id, _AttachType = _AttachType.DocPayFactor };
        db.Attachments.AddRange(paymentFile, closedFile);
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();
        Assert.True(await access.CanAsync("Attachment", "View", paymentFile.Id, Ct));
        Assert.True(await access.CanAsync("Attachment", "Delete", paymentFile.Id, Ct));
        Assert.False(await access.CanAsync("Attachment", "Delete", closedFile.Id, Ct));
        Assert.True(await access.CanCreateAsync(new Attachment
        {
            EntityId = initial.Id, _AttachType = _AttachType.DocPayPreFactor, UserCreatorID = actor.Id
        }, Ct));
        Assert.False(await access.CanAsync("Attachment", "View_DocPayPreFactor", paymentFile.Id, Ct));

        var ownOverride = Access(overrideActor);
        Assert.True(await ownOverride.CanAsync("Attachment", "View", paymentFile.Id, Ct));
        Assert.False(await ownOverride.CanAsync("Attachment", "Delete", paymentFile.Id, Ct));
        Assert.True(await ownOverride.CanAsync("Accountancy", "Edit", pending.Id, Ct));
        Assert.False(await ownOverride.CanAsync("Accountancy", "Edit", initial.Id, Ct));
        Assert.False(await ownOverride.CanAsync("Accountancy", "Delete", pending.Id, Ct));
    }

    [TaxationSqlFact]
    public async Task SharedPreFactorCardsAndCartableInvoicesTranslateStatementQueries()
    {
        await using var db = Open();
        var connection = new SqlConnectionStringBuilder(options.Extensions.OfType<RelationalOptionsExtension>().Single().ConnectionString);
        connection.InitialCatalog += "_Identity";
        await using var users = new UserContextDb(new DbContextOptionsBuilder<UserContextDb>().UseSqlServer(connection.ConnectionString).Options);
        await users.Database.EnsureCreatedAsync(Ct);
        var actor = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        var other = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        users.Users.AddRange(actor, other);
        foreach (var permissionEntity in new[] { "PreFactor", "Accountancy" })
            users.AccessUserPermissions.Add(new()
            {
                UserId = actor.Id, IsAllowed = true,
                Scope = permissionEntity == "Accountancy" ? AccessScopes.Own : AccessScopes.All,
                AccessPermission = new()
                {
                    Key = "View", SupportsScope = true,
                    AccessEntity = new() { Key = permissionEntity, DbContextName = "Fixture", ModelFullName = permissionEntity }
                }
            });
        await users.SaveChangesAsync(Ct);

        var sales = new PreFactor { Id = Guid.NewGuid(), UserCreatorID = actor.Id,
            Pftype = (int)CRM.Core.Domain.PreFactors.Enum.PreFactorEnum.در_انتظار_تایید_مدیر_فروش, SumTotalAmount = 1000, PaymentAmount = 1000 };
        var financial = new PreFactor { Id = Guid.NewGuid(), UserCreatorID = actor.Id,
            Pftype = (int)CRM.Core.Domain.PreFactors.Enum.PreFactorEnum.در_انتظار_تایید_مالی, SumTotalAmount = 1000, PaymentAmount = 1000 };
        db.AddRange(sales, financial);
        foreach (var pf in new[] { sales, financial })
        {
            Accountancy Receipt(PayTypeEnum payType, decimal amount, string owner, bool settled = false) => new()
            {
                Id = Guid.NewGuid(), pfid = pf.Id, InvoiceType = InvoiceTypeEnum.پیش_فاکتور,
                AccType = AcEnum.واریزی, PayType = payType, credit = amount,
                UserCreatorID = owner, Vosoled = settled, Status = AccStatusEnum.ثبت_اولیه
            };
            db.AddRange(Receipt(PayTypeEnum.نقدی, 100, actor.Id),
                Receipt(PayTypeEnum.چکی, 200, actor.Id, true),
                Receipt(PayTypeEnum.تهاتری, 50, actor.Id),
                Receipt(PayTypeEnum.نقدی, 500, other.Id));
        }
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();
        var scopes = new AccessScopeService(users);
        var access = new DocumentAccessService(new RuleSubject(actor.Id), scopes, db, new SalesDocumentAccess(scopes));
        // Statement View scope includes the creator of the statement or its parent;
        // the independent queue and linked statements use the same ownership rule.
        var cards = new CRM.Infrastructures.Sql.PreFactors.Repositories.PreFactorCardReadRepository(db, access, null!, null!);
        var details = await cards.GetAsync([sales.Id, financial.Id], false, Ct);
        foreach (var pf in new[] { sales, financial })
        {
            Assert.Equal(850m, details[pf.Id].PaidAmount);
            Assert.Equal(150m, details[pf.Id].RemainingAmount);
            Assert.Equal(4, details[pf.Id].StatementCount);
            Assert.Equal(4, details[pf.Id].VisibleStatementCount);
        }
        var repository = new CRM.Infrastructures.Sql.Accountancies.Repositories.AccountancyRepository(db, access);
        var invoices = await repository.GetCartableAsync(null, 0, 1, null, Ct);
        Assert.Equal(8, invoices.Items.Count);
        Assert.Equal(8, invoices.FilterCounts[1]);
        Assert.Equal(2, invoices.Items.Count(row => row.UserCreatorID == other.Id));
        Assert.Contains(invoices.Items, row => row.PayType == PayTypeEnum.تهاتری);
        Assert.Contains(invoices.Items, row => row.PayType == PayTypeEnum.چکی);
        Assert.False((await access.GetCartableAccessAsync(Ct)).Invoice);
        var filtered = await repository.GetCartableAsync(null, 0, 1, PayTypeEnum.تهاتری, Ct, AcEnum.واریزی, 99);
        Assert.Equal(1, filtered.Page);
        Assert.Equal(50, filtered.PageSize);
        Assert.Equal(2, filtered.TotalCount);
        Assert.Equal(2, filtered.FilterCounts[1]);
        Assert.All(filtered.Items, row => Assert.Equal(PayTypeEnum.تهاتری, row.PayType));
        var empty = await repository.GetCartableAsync(null, 0, 1, PayTypeEnum.تهاتری, Ct, AcEnum.برگشتی, 2);
        Assert.Empty(empty.Items);
        Assert.Equal(0, empty.TotalCount);
        Assert.Equal(1, empty.Page);

        Accountancy Return(string owner, AccStatusEnum status) => new()
        {
            Id = Guid.NewGuid(), pfid = sales.Id, InvoiceType = InvoiceTypeEnum.پیش_فاکتور,
            AccType = AcEnum.برگشتی, PayType = PayTypeEnum.تهاتری, BackWard = 1m,
            UserCreatorID = owner, Status = status, VosolDateM = new DateTime(2026, 12, 1)
        };
        db.Accountancies.AddRange(Enumerable.Range(0, 51).Select(_ => Return(actor.Id, AccStatusEnum.در_دست_تایید)));
        db.Accountancies.AddRange(Return(other.Id, AccStatusEnum.در_دست_تایید),
            Return(actor.Id, AccStatusEnum.تایید_شده), Return(actor.Id, AccStatusEnum.رد_شده));
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();
        var page1 = await repository.GetCartableAsync(null, 0, 1, PayTypeEnum.تهاتری, Ct, AcEnum.برگشتی, 1);
        var page2 = await repository.GetCartableAsync(null, 0, 1, PayTypeEnum.تهاتری, Ct, AcEnum.برگشتی, 2);
        Assert.Equal(52, page1.TotalCount);
        Assert.Equal(54, page1.FilterCounts[-1]);
        Assert.Equal(52, page1.FilterCounts[1]);
        Assert.Equal(1, page1.FilterCounts[2]);
        Assert.Equal(1, page1.FilterCounts[3]);
        Assert.Equal(50, page1.Items.Count);
        Assert.Equal(2, page2.Items.Count);
        Assert.Empty(page1.Items.Select(row => row.Id).Intersect(page2.Items.Select(row => row.Id)));
        Assert.Single(page1.Items.Concat(page2.Items).Where(row => row.UserCreatorID == other.Id));

        var filter = new QueryFilter(null, 0, 0, null, true, false, null, true,
            new DateTime(2026, 12, 1), new DateTime(2026, 12, 2).AddTicks(-1), true, actor.Id);
        var filteredPage = await repository.GetCartableAsync(null, 0, 1, PayTypeEnum.تهاتری, Ct, page: 1, filter: filter);
        Assert.Equal(51, filteredPage.TotalCount);
        Assert.Equal(50, filteredPage.Items.Count);
        Assert.Equal(53, filteredPage.FilterCounts[-1]);
        Assert.False(await access.CanExportExcelAsync("Accountancy", Ct));
        var deniedExport = await repository.GetCartableAsync(null, 0, 1, PayTypeEnum.تهاتری, Ct, filter: filter, exportExcel: true);
        Assert.Empty(deniedExport.Items);

        var entity = await users.AccessEntities.SingleAsync(e => e.Key == "Accountancy", Ct);
        users.AccessUserPermissions.Add(new()
        {
            UserId = actor.Id, IsAllowed = true, Scope = AccessScopes.All,
            AccessPermission = new() { AccessEntity = entity, Key = "ExportExcel", SupportsScope = false }
        });
        await users.SaveChangesAsync(Ct);
        var exportScopes = new AccessScopeService(users);
        var exportAccess = new DocumentAccessService(new RuleSubject(actor.Id), exportScopes, db, new SalesDocumentAccess(exportScopes));
        Assert.True(await exportAccess.CanExportExcelAsync("Accountancy", Ct));
        var exportRepository = new CRM.Infrastructures.Sql.Accountancies.Repositories.AccountancyRepository(db, exportAccess);
        var exported = await exportRepository.GetCartableAsync(null, 0, 1, PayTypeEnum.تهاتری, Ct, filter: filter, exportExcel: true);
        Assert.Equal(51, exported.Items.Count);
        Assert.True(page1.Items.Concat(page2.Items).Where(row => row.UserCreatorID == actor.Id)
            .Select(row => row.Id).ToHashSet().SetEquals(exported.Items.Select(row => row.Id)));
        Assert.All(exported.Items, row => Assert.Equal(actor.Id, row.UserCreatorID));

        // A user with exact grants does not need the legacy general View grant.
        var general = await users.AccessUserPermissions.SingleAsync(p =>
            p.UserId == actor.Id && p.AccessPermission.AccessEntityId == entity.Id &&
            p.AccessPermission.Key == "View", Ct);
        general.IsAllowed = false;
        foreach (var (key, scope) in new[] {
            ("ViewBarter", AccessScopes.All), ("ViewCash", AccessScopes.Own),
            ("ApproveDepositBarter", AccessScopes.All) })
            users.AccessUserPermissions.Add(new()
            {
                UserId = actor.Id, IsAllowed = true, Scope = scope,
                AccessPermission = new() { AccessEntity = entity, Key = key, SupportsScope = true }
            });
        var otherDeposit = new Accountancy
        {
            Id = Guid.NewGuid(), pfid = sales.Id, InvoiceType = InvoiceTypeEnum.پیش_فاکتور,
            AccType = AcEnum.واریزی, PayType = PayTypeEnum.تهاتری, credit = 75m,
            UserCreatorID = other.Id, Status = AccStatusEnum.در_دست_تایید
        };
        db.Accountancies.Add(otherDeposit);
        await db.SaveChangesAsync(Ct);
        await users.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();
        var exactScopes = new AccessScopeService(users);
        var exact = new DocumentAccessService(new RuleSubject(actor.Id), exactScopes, db, new SalesDocumentAccess(exactScopes));
        Assert.True(await exact.HasViewAsync("Accountancy", Ct));
        Assert.True(await exact.HasCapabilityAsync("Accountancy", "View", Ct));
        Assert.True((await exact.GetCartableAccessAsync(Ct)).Invoice);
        Assert.True(await exact.CanViewAccountancyPaymentTypeAsync(PayTypeEnum.تهاتری, Ct));
        Assert.True(await exact.CanViewAccountancyPaymentTypeAsync(PayTypeEnum.نقدی, Ct));
        Assert.False(await exact.CanViewAccountancyPaymentTypeAsync(PayTypeEnum.چکی, Ct));
        Assert.False(await exact.CanViewAccountancyPaymentTypeAsync(PayTypeEnum.اعتباری, Ct));
        var exactRows = await (await exact.ApplyAsync(db.Accountancies.AsNoTracking(), "View", Ct)).ToListAsync(Ct);
        Assert.Contains(exactRows, row => row.Id == otherDeposit.Id);
        Assert.All(exactRows, row => Assert.True(row.PayType is PayTypeEnum.تهاتری or PayTypeEnum.نقدی));
        Assert.True(await exact.CanAsync("Accountancy", "View", otherDeposit.Id, Ct));
        Assert.True(await exact.CanAsync("Accountancy", "Approve", otherDeposit.Id, Ct));
        var exactIds = exactRows.Select(row => row.Id).ToArray();
        var exactApproval = await exact.AllowedIdsAsync("Accountancy", "Approve", exactIds, Ct);
        Assert.True(exactApproval.SetEquals(exactRows
            .Where(row => row.PayType == PayTypeEnum.تهاتری && row.AccType == AcEnum.واریزی)
            .Select(row => row.Id)));
        var returnRow = exactRows.First(row => row.AccType == AcEnum.برگشتی);
        Assert.False(await exact.CanAsync("Accountancy", "Approve", returnRow.Id, Ct));
        var linked = await (await exact.ApplyPreFactorRelatedViewAsync(db.Accountancies.AsNoTracking(), Ct)).ToListAsync(Ct);
        Assert.Contains(linked, row => row.Id == otherDeposit.Id);
        Assert.All(linked, row => Assert.True(row.PayType is PayTypeEnum.نقدی or PayTypeEnum.تهاتری));
        var exactRepo = new CRM.Infrastructures.Sql.Accountancies.Repositories.AccountancyRepository(db, exact);
        var exactExport = await exactRepo.GetCartableAsync(null, 0, -1, null, Ct, exportExcel: true);
        Assert.True(exactRows.Select(row => row.Id).ToHashSet().SetEquals(exactExport.Items.Select(row => row.Id)));
        var barterPage = await exactRepo.GetCartableAsync(null, 0, 1, PayTypeEnum.تهاتری, Ct, page: 1);
        Assert.Equal(exactRows.Count(row => row.PayType == PayTypeEnum.تهاتری), barterPage.FilterCounts[-1]);
        Assert.Equal(exactRows.Count(row => row.PayType == PayTypeEnum.تهاتری &&
            row.Status is AccStatusEnum.ثبت_اولیه or AccStatusEnum.در_دست_تایید), barterPage.TotalCount);
        Assert.All(barterPage.Items, row => Assert.Equal(PayTypeEnum.تهاتری, row.PayType));
        var forbiddenPage = await exactRepo.GetCartableAsync(null, 0, -1, PayTypeEnum.چکی, Ct, page: 1);
        Assert.Empty(forbiddenPage.Items);
        Assert.All(forbiddenPage.FilterCounts.Values, count => Assert.Equal(0, count));
        var forbiddenExport = await exactRepo.GetCartableAsync(null, 0, -1, PayTypeEnum.چکی, Ct, exportExcel: true);
        Assert.Empty(forbiddenExport.Items);

        // Approval alone cannot restore access after the exact View grant is denied.
        var barterGrant = await users.AccessUserPermissions.SingleAsync(p =>
            p.UserId == actor.Id && p.AccessPermission.AccessEntityId == entity.Id &&
            p.AccessPermission.Key == "ViewBarter", Ct);
        barterGrant.IsAllowed = false;
        await users.SaveChangesAsync(Ct);
        var deniedScopes = new AccessScopeService(users);
        var denied = new DocumentAccessService(new RuleSubject(actor.Id), deniedScopes, db, new SalesDocumentAccess(deniedScopes));
        Assert.False(await denied.CanAsync("Accountancy", "View", otherDeposit.Id, Ct));
        Assert.False(await denied.CanAsync("Accountancy", "Approve", otherDeposit.Id, Ct));
        Assert.False(await denied.CanViewAccountancyPaymentTypeAsync(PayTypeEnum.تهاتری, Ct));
        Assert.Empty(await denied.AllowedIdsAsync("Accountancy", "Approve", exactIds, Ct));
        var deniedRepo = new CRM.Infrastructures.Sql.Accountancies.Repositories.AccountancyRepository(db, denied);
        var revokedBarterPage = await deniedRepo.GetCartableAsync(null, 0, -1, PayTypeEnum.تهاتری, Ct, page: 1);
        Assert.Empty(revokedBarterPage.Items);
        Assert.All(revokedBarterPage.FilterCounts.Values, count => Assert.Equal(0, count));
    }

    [TaxationSqlFact]
    public async Task AccountancyViewAndFinancialSubmissionShareParentOwnershipAndRecordEligibility()
    {
        await using var db = Open();
        var connection = new SqlConnectionStringBuilder(options.Extensions.OfType<RelationalOptionsExtension>().Single().ConnectionString);
        connection.InitialCatalog += "_Identity";
        await using var users = new UserContextDb(new DbContextOptionsBuilder<UserContextDb>().UseSqlServer(connection.ConnectionString).Options);
        await users.Database.EnsureCreatedAsync(Ct);
        var actor = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        var other = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        users.Users.AddRange(actor, other);
        var entity = new AccessEntity { Key = "Accountancy", DbContextName = "Fixture", ModelFullName = nameof(Accountancy) };
        var view = new AccessUserPermission
        {
            UserId = actor.Id, IsAllowed = true, Scope = AccessScopes.Own,
            AccessPermission = new() { AccessEntity = entity, Key = "View", SupportsScope = true }
        };
        var submit = new AccessUserPermission
        {
            UserId = actor.Id, IsAllowed = true, Scope = AccessScopes.Own,
            AccessPermission = new() { AccessEntity = entity, Key = "SendToFinancial", SupportsScope = true }
        };
        users.AccessUserPermissions.AddRange(view, submit);
        await users.SaveChangesAsync(Ct);
        var pf = new PreFactor { Id = Guid.NewGuid(), UserCreatorID = actor.Id };
        var deal = new Deal { Id = Guid.NewGuid(), UserCreatorID = actor.Id };
        var closedDeal = new Deal { Id = Guid.NewGuid(), UserCreatorID = actor.Id,
            FinancialStatus = DealFinancialStausEnum.تایید_شده };
        Accountancy Row(string owner, AccStatusEnum status = AccStatusEnum.ثبت_اولیه) => new()
        {
            Id = Guid.NewGuid(), UserCreatorID = owner, InvoiceType = InvoiceTypeEnum.پیش_فاکتور,
            AccType = AcEnum.واریزی, PayType = PayTypeEnum.نقدی, Status = status
        };
        var own = Row(actor.Id);
        var byPf = Row(other.Id, AccStatusEnum.رد_شده);
        byPf.pfid = pf.Id;
        var byDeal = Row(other.Id);
        byDeal.Deal = deal;
        var unrelated = Row(other.Id);
        var approved = Row(actor.Id, AccStatusEnum.تایید_شده);
        var awaiting = Row(actor.Id, AccStatusEnum.در_دست_تایید);
        var closed = Row(actor.Id);
        closed.Deal = closedDeal;
        var deleted = Row(actor.Id);
        deleted.IsDeleted = true;
        db.AddRange(pf, own, byPf, byDeal, unrelated, approved, awaiting, closed, deleted);
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();
        DocumentAccessService Access()
        {
            var scopes = new AccessScopeService(users);
            return new(new RuleSubject(actor.Id), scopes, db, new SalesDocumentAccess(scopes));
        }
        var access = Access();
        var ids = new[] { own.Id, byPf.Id, byDeal.Id, unrelated.Id, approved.Id, awaiting.Id, closed.Id, deleted.Id };
        var visible = await access.AllowedIdsAsync("Accountancy", "View", ids, Ct);
        Assert.True(visible.SetEquals([own.Id, byPf.Id, byDeal.Id, approved.Id, awaiting.Id, closed.Id]));
        var sendable = await access.AllowedIdsAsync("Accountancy", "SendToFinancial", ids, Ct);
        Assert.True(sendable.SetEquals([own.Id, byPf.Id, byDeal.Id]));
        foreach (var id in ids)
            Assert.Equal(sendable.Contains(id), await access.CanAsync("Accountancy", "SendToFinancial", id, Ct));
        submit.IsAllowed = false;
        await users.SaveChangesAsync(Ct);
        Assert.Empty(await Access().AllowedIdsAsync("Accountancy", "SendToFinancial", ids, Ct));
    }

    [TaxationSqlFact]
    public async Task QueuedSupplySmsRequiresCurrentAssignmentStageAndRecipientView()
    {
        await using var db = Open();
        var connection = new SqlConnectionStringBuilder(options.Extensions.OfType<RelationalOptionsExtension>().Single().ConnectionString);
        connection.InitialCatalog += "_Identity";
        await using var users = new UserContextDb(new DbContextOptionsBuilder<UserContextDb>().UseSqlServer(connection.ConnectionString).Options);
        await users.Database.EnsureCreatedAsync(Ct);
        var recipient = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        var other = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        users.Users.AddRange(recipient, other);
        var grant = new AccessUserPermission
        {
            UserId = recipient.Id, IsAllowed = true, Scope = AccessScopes.All,
            AccessPermission = new()
            {
                Key = "View", SupportsScope = true,
                AccessEntity = new() { Key = "PreFactor", DbContextName = "Fixture", ModelFullName = "PreFactor" }
            }
        };
        users.AccessUserPermissions.Add(grant);
        await users.SaveChangesAsync(Ct);
        var row = new PreFactor { Id = Guid.NewGuid(), UserCreatorID = other.Id,
            UserTaminId = Guid.Parse(recipient.Id), Pftype = 1 };
        db.PreFactors.Add(row);
        await db.SaveChangesAsync(Ct);
        DocumentAccessService Access()
        {
            var scopes = new AccessScopeService(users);
            return new(new RuleSubject(other.Id), scopes, db, new SalesDocumentAccess(scopes));
        }
        Assert.True(await Access().CanNotifyAssignedSupplyExpertAsync(row.Id, recipient.Id, Ct));
        Assert.False(await Access().CanNotifyAssignedSupplyExpertAsync(row.Id, other.Id, Ct));
        Assert.False(await Access().CanNotifyAssignedSupplyExpertAsync(Guid.NewGuid(), recipient.Id, Ct));
        row.Pftype = 2;
        await db.SaveChangesAsync(Ct);
        Assert.False(await Access().CanNotifyAssignedSupplyExpertAsync(row.Id, recipient.Id, Ct));
        row.Pftype = 1;
        await db.SaveChangesAsync(Ct);
        grant.IsAllowed = false;
        await users.SaveChangesAsync(Ct);
        Assert.False(await Access().CanNotifyAssignedSupplyExpertAsync(row.Id, recipient.Id, Ct));
        grant.IsAllowed = true;
        await users.SaveChangesAsync(Ct);
        row.IsDeleted = true;
        await db.SaveChangesAsync(Ct);
        Assert.False(await Access().CanNotifyAssignedSupplyExpertAsync(row.Id, recipient.Id, Ct));
    }

    [TaxationSqlFact]
    public async Task ReceivedChequeQueueIntersectsCheckAndAccountancyViewBeforeCounting()
    {
        await using var db = Open();
        var connection = new SqlConnectionStringBuilder(options.Extensions.OfType<RelationalOptionsExtension>().Single().ConnectionString);
        connection.InitialCatalog += "_Identity";
        await using var users = new UserContextDb(new DbContextOptionsBuilder<UserContextDb>().UseSqlServer(connection.ConnectionString).Options);
        await users.Database.EnsureCreatedAsync(Ct);
        var actor = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        var other = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        users.Users.AddRange(actor, other);
        AccessUserPermission Grant(string entity, int scope) => new()
        {
            UserId = actor.Id, IsAllowed = true, Scope = (byte)scope,
            AccessPermission = new()
            {
                Key = "View", SupportsScope = true,
                AccessEntity = new() { Key = entity, DbContextName = "Fixture", ModelFullName = entity }
            }
        };
        var chequeGrant = Grant("Check", AccessScopes.Own);
        var accountancyGrant = Grant("Accountancy", AccessScopes.All);
        users.AccessUserPermissions.AddRange(chequeGrant, accountancyGrant);
        await users.SaveChangesAsync(Ct);
        var pf = new PreFactor { Id = Guid.NewGuid(), UserCreatorID = actor.Id };
        db.PreFactors.Add(pf);
        Accountancy Row(string owner, PayTypeEnum payType) => new()
        {
            Id = Guid.NewGuid(), pfid = pf.Id, InvoiceType = InvoiceTypeEnum.پیش_فاکتور,
            AccType = AcEnum.واریزی, PayType = payType, credit = 100m, UserCreatorID = owner,
            Status = AccStatusEnum.در_دست_تایید
        };
        var own = Row(actor.Id, PayTypeEnum.چکی);
        var foreign = Row(other.Id, PayTypeEnum.چکی);
        var deleted = Row(actor.Id, PayTypeEnum.چکی);
        deleted.IsDeleted = true;
        db.Accountancies.AddRange(own, foreign, deleted, Row(actor.Id, PayTypeEnum.نقدی));
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();
        CRM.Infrastructures.Sql.Accountancies.Repositories.AccountancyRepository Repository()
        {
            var scopes = new AccessScopeService(users);
            return new(db, new DocumentAccessService(new RuleSubject(actor.Id), scopes, db, new SalesDocumentAccess(scopes)));
        }
        var repo = Repository();
        var ordinary = await repo.GetCartableAsync(null, 0, -1, PayTypeEnum.چکی, Ct);
        Assert.True(ordinary.Items.Select(row => row.Id).ToHashSet().SetEquals([own.Id, foreign.Id]));
        var scoped = await repo.GetCartableAsync(null, 0, -1, null, Ct, page: 1, receivedChecksOnly: true);
        Assert.Equal(own.Id, Assert.Single(scoped.Items).Id);
        Assert.Equal(1, scoped.TotalCount);
        Assert.Equal(1, scoped.FilterCounts[-1]);
        Assert.Equal(1, scoped.FilterCounts[1]);
        chequeGrant.Scope = AccessScopes.All;
        accountancyGrant.Scope = AccessScopes.Own;
        await users.SaveChangesAsync(Ct);
        scoped = await Repository().GetCartableAsync(null, 0, -1, null, Ct, receivedChecksOnly: true);
        Assert.Equal(own.Id, Assert.Single(scoped.Items).Id);
        chequeGrant.IsAllowed = false;
        await users.SaveChangesAsync(Ct);
        var denied = await Repository().GetCartableAsync(null, 0, -1, null, Ct, receivedChecksOnly: true);
        Assert.Empty(denied.Items);
        Assert.All(denied.FilterCounts.Values, count => Assert.Equal(0, count));
    }

    [TaxationSqlFact]
    public async Task PagedRequestAmountsPreserveRelatedRowsAndSupplierTotals()
    {
        await using var db = Open();
        var supplier = Guid.NewGuid();
        var request = new CRM.Core.Domain.RequestAmounts.Entities.RequestAmount
        {
            Id = Guid.NewGuid(), TargetPersonId = supplier, Amount = 500, AcceptedAmount = 500,
            RequestAmountType = CRM.Core.Domain.RequestAmounts.Enums.RequestAmountTypeEnum.بابت_بدهی
        };
        var supplies = new[] { 200m, 300m }.Select((amount, index) => new CRM.Core.Domain.Supplies.Entities.SupplyFactor
        {
            Id = Guid.NewGuid(), SupplierId = supplier, PaymentAmount = amount, SerialNumber = "SF-" + index
        }).ToArray();
        var orders = new[] { "customer A", "customer B", "customer C" }.Select(name =>
            new CRM.Core.Domain.Orders.Entities.OrderHead { Id = Guid.NewGuid(), CustomerTxt = name }).ToArray();
        var payment = new CRM.Core.Domain.Payments.Entities.Payment { Id = Guid.NewGuid(), Amount = 120 };
        db.Add(request);
        db.AddRange(supplies);
        db.AddRange(orders);
        db.Add(payment);
        db.RequestAmountSupplyFactors.AddRange(supplies.Select(row =>
            new CRM.Core.Domain.RequestAmounts.Entities.RequestAmountSupplyFactor { RequestAmountId = request.Id, SupplyFactorId = row.Id }));
        db.RequestAmountOrderHeads.AddRange(orders.Select(row =>
            new CRM.Core.Domain.RequestAmounts.Entities.RequestAmountOrderHead { RequestAmountId = request.Id, OrderHeadId = row.Id }));
        db.RequestAmountPayments.Add(new() { RequestAmountId = request.Id, PaymentId = payment.Id, Amount = 120 });
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();
        var repo = new CRM.Infrastructures.Sql.RequestAmounts.Repositories.RequestAmountRepository(db, TaxationFixtureAccess.Instance);
        var legacy = Assert.Single((await repo.GetListAsync(-1, null, 0, null, "", true, Ct)).Data);
        var paged = Assert.Single((await repo.GetListAsync(-1, null, 0, null, "", true, Ct, page: 1)).Data);
        Assert.Equal(legacy.RequestAmount.Id, paged.RequestAmount.Id);
        Assert.Equal(supplies.Select(row => row.SerialNumber).Order(), paged.SupplyFactorSerials.Order());
        Assert.Equal(legacy.SupplyFactorSerials.Order(), paged.SupplyFactorSerials.Order());
        Assert.Equal(orders.Select(row => row.OrderNumber).Order(), paged.OrderHeadSerials.Order());
        Assert.Equal(legacy.OrderHeadSerials.Order(), paged.OrderHeadSerials.Order());
        Assert.Equal(legacy.CustomerNames.Order(), paged.CustomerNames.Order());
        Assert.Equal(3, paged.CustomerNames.Count);
        Assert.Equal(120m, paged.TotalPaymentAmount);
        Assert.Equal(500m, paged.TotalSupplyFactor);
        Assert.Equal(120m, paged.TotalSupplyPayment);
        Assert.Equal(380m, paged.SupplierDebt);
        Assert.Equal(legacy.TotalPaymentAmount, paged.TotalPaymentAmount);
        Assert.Equal(legacy.SupplierDebt, paged.SupplierDebt);
    }

    [TaxationSqlFact]
    public async Task SepidarCardLookupCombinesMappedAndDirectInvoicesWithoutDoubleCounting()
    {
        await using var db = Open();
        var connection = new SqlConnectionStringBuilder(options.Extensions.OfType<RelationalOptionsExtension>().Single().ConnectionString);
        connection.InitialCatalog += "_Identity";
        await using var users = new UserContextDb(new DbContextOptionsBuilder<UserContextDb>().UseSqlServer(connection.ConnectionString).Options);
        await users.Database.EnsureCreatedAsync(Ct);
        var actor = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        users.Users.Add(actor);
        foreach (var name in new[] { "PreFactor", "Factor" })
        {
            var entity = new AccessEntity { Key = name, DbContextName = "Fixture", ModelFullName = name };
            foreach (var action in name == "Factor" ? new[] { "View", "ViewExternal" } : new[] { "View" })
                users.AccessUserPermissions.Add(new()
                {
                    UserId = actor.Id, IsAllowed = true, Scope = AccessScopes.All,
                    AccessPermission = new() { AccessEntity = entity, Key = action, SupportsScope = true }
                });
        }
        await users.SaveChangesAsync(Ct);
        var created = new DateTime(2026, 12, 1);
        var pf = new PreFactor { Id = Guid.NewGuid(), UserCreatorID = actor.Id, CreateDate = created, SerialNumber = 123456 };
        var factor = new Factor { Id = Guid.NewGuid(), PfactorID = pf.Id, UserCreatorID = actor.Id };
        var softwareId = CRM.Core.Domain.ExternalSoftwares.ExternalSoftwareIds.Sepidar1SoftwareId;
        if (!await db.ExternalSoftwares.AnyAsync(row => row.Id == softwareId, Ct))
            db.ExternalSoftwares.Add(new() { Id = softwareId, Title = "Fixture accounting", SoftwareType = CRM.Core.Domain.ExternalSoftwares.Enums.SoftwareTypeEnum.حسابداری });
        db.AddRange(pf, factor);
        foreach (var id in new[] { "1", "2", "4", "999" })
            db.ExternalMappings.Add(new()
            {
                Id = Guid.NewGuid(), EntityId = factor.Id, EntityName = nameof(Factor), ExternalSoftwareId = softwareId,
                MapType = CRM.Core.Domain.ExternalSoftwares.Enums.ExternalMappingTypeEnum.فاکتور, ExEntityName = "Invoice", ExEntityId = id
            });
        await db.SaveChangesAsync(Ct);
        // Only the disposable LocalDB database created by this test class.
        // Match the narrow three-column Sepidar projection, not the production view.
        await db.Database.ExecuteSqlRawAsync("IF SCHEMA_ID(N'SLS') IS NULL EXEC(N'CREATE SCHEMA SLS');", Ct);
        await db.Database.ExecuteSqlRawAsync("CREATE TABLE SLS.CardInvoiceFixture (InvoiceId int NOT NULL, QuotationNumber int NULL, CreationDate datetime2 NULL);", Ct);
        await db.Database.ExecuteSqlRawAsync("CREATE VIEW SLS.vwInvoice AS SELECT InvoiceId, QuotationNumber, CreationDate FROM SLS.CardInvoiceFixture;", Ct);
        await db.Database.ExecuteSqlInterpolatedAsync($@"
            INSERT INTO SLS.CardInvoiceFixture (InvoiceId, QuotationNumber, CreationDate)
            VALUES (1, {pf.SerialNumber}, {created.AddDays(1)}),
                   (2, NULL, {created.AddDays(-1)}),
                   (3, {pf.SerialNumber}, {created.AddDays(-1)}),
                   (4, {pf.SerialNumber}, {created.AddDays(-1)});", Ct);
        var interceptor = new ExternalCardReadInterceptor();
        await using var external = new CRM.Infrastructures.Sql.Sepidar1ContextDb(
            new DbContextOptionsBuilder<CRM.Infrastructures.Sql.Sepidar1ContextDb>()
                .UseSqlServer(options.Extensions.OfType<RelationalOptionsExtension>().Single().ConnectionString)
                .AddInterceptors(interceptor).Options);
        var scopes = new AccessScopeService(users);
        var access = new DocumentAccessService(new RuleSubject(actor.Id), scopes, db, new SalesDocumentAccess(scopes));
        var cards = new CRM.Infrastructures.Sql.PreFactors.Repositories.PreFactorCardReadRepository(db, access, external, null!);
        var detail = (await cards.GetAsync([pf.Id], true, Ct))[pf.Id];
        Assert.Equal(3, detail.ExternalInvoiceCount);
        Assert.Equal(1, detail.LegacyFirstConnectorInvoiceCount);
        Assert.Equal(1, interceptor.Commands);
    }

    private sealed class ExternalCardReadInterceptor : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
    {
        public int Commands { get; private set; }
        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
            System.Data.Common.DbCommand command, Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("[SLS].[vwInvoice]", StringComparison.OrdinalIgnoreCase)) Commands++;
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    [TaxationSqlFact]
    public async Task TransferQueueReusesStatusCountsWithoutChangingDraftSemantics()
    {
        await using var db = Open();
        var status = CRM.Core.Domain.Transfers.Entities.TransferStatusEnum.در_دست_تایید;
        CRM.Core.Domain.Transfers.Entities.Transfer Row(CRM.Core.Domain.Transfers.Entities.TransferStatusEnum state, string description, bool deleted = false) =>
            new() { Id = Guid.NewGuid(), Status = state, Description = description, IsDeleted = deleted, Amount = 10,
                CreateDate = new DateTime(2026, 12, 1) };
        var first = Row(status, "needle");
        var second = Row(status, "other");
        db.Transfers.AddRange(first, second, Row(CRM.Core.Domain.Transfers.Entities.TransferStatusEnum.ثبت_اولیه, "needle"),
            Row(CRM.Core.Domain.Transfers.Entities.TransferStatusEnum.تایید_شده, "needle"), Row(status, "needle", true));
        await db.SaveChangesAsync(Ct);
        var repo = new CRM.Infrastructures.Sql.Transfers.Repositories.TransferRepository(db, TaxationFixtureAccess.Instance);
        var all = await repo.GetTableAsync(new("1", 0, 1, null, 0, null, false, 1), Ct);
        Assert.Equal(4, all.RecordsTotal);
        Assert.Equal(2, all.RecordsFiltered);
        Assert.Equal(3, all.FilterCounts[1]);
        var next = await repo.GetTableAsync(new("2", 1, 1, null, 0, null, false, 1), Ct);
        Assert.NotEqual(Assert.Single(all.Data).Id, Assert.Single(next.Data).Id);
        var searched = await repo.GetTableAsync(new("3", 0, 50, "needle", -1, null, false, 1), Ct);
        Assert.Equal(4, searched.RecordsTotal);
        Assert.Equal(1, searched.RecordsFiltered);
        Assert.Equal(2, searched.FilterCounts[1]);
        Assert.Equal(first.Id, Assert.Single(searched.Data).Id);
    }

    [TaxationSqlFact]
    public async Task FactorAmountSummaryUsesOneReadAndPreservesNullableTotals()
    {
        var counter = new PerformanceReadInterceptor();
        await using var db = new CRM.Infrastructures.Sql.CRMContextDb(
            new DbContextOptionsBuilder<CRM.Infrastructures.Sql.CRMContextDb>(options).AddInterceptors(counter).Options);
        var customer = new Customer { Id = Guid.NewGuid(), CompanyName = "Fixture" };
        var firstPf = new PreFactor { Id = Guid.NewGuid(), CustomerId = customer.Id };
        var secondPf = new PreFactor { Id = Guid.NewGuid(), CustomerId = customer.Id };
        Factor Invoice(Guid pfId, bool deleted = false) => new()
        { Id = Guid.NewGuid(), CustomerId = customer.Id, PfactorID = pfId, IsDeleted = deleted };
        var first = Invoice(firstPf.Id);
        var second = Invoice(firstPf.Id);
        var unrelated = Invoice(secondPf.Id);
        var deleted = Invoice(firstPf.Id, true);
        db.AddRange(customer, firstPf, secondPf, first, second, unrelated, deleted);
        Accountancy Entry(Factor factor, AcEnum kind, decimal? amount, bool isDeleted = false) => new()
        {
            Id = Guid.NewGuid(), fid = factor.Id, AccType = kind, IsDeleted = isDeleted,
            debit = kind == AcEnum.بدهکاری ? amount : null, credit = kind == AcEnum.واریزی ? amount : null
        };
        db.Accountancies.AddRange(Entry(first, AcEnum.بدهکاری, 100), Entry(second, AcEnum.بدهکاری, 200),
            Entry(first, AcEnum.واریزی, 40), Entry(second, AcEnum.واریزی, 60),
            Entry(second, AcEnum.برگشتی, 20), Entry(first, AcEnum.واریزی, 999, true),
            Entry(deleted, AcEnum.بدهکاری, 999), Entry(unrelated, AcEnum.بدهکاری, 70));
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();
        var service = new CRM.EndPoint.FrontEnd.Services.Service(db, null!, null!, null!, null!, null!, null!);
        decimal? Value(object result, string name) => (decimal?)result.GetType().GetProperty(name)!.GetValue(result);
        counter.Commands.Clear();
        var summary = await service.getDetailAmountFactor(customer.Id, firstPf.Id);
        Assert.Equal(300m, Value(summary, "FacAmount"));
        Assert.Equal(100m, Value(summary, "FacPayment"));
        Assert.Equal(200m, Value(summary, "Remained"));
        Assert.Single(counter.Commands);
        Assert.Contains("[Accountancies]", counter.Commands[0]);
        Assert.Contains("[Factors]", counter.Commands[0]);
        summary = await service.getDetailAmountFactor(customer.Id, null);
        Assert.Equal(370m, Value(summary, "FacAmount"));
        summary = await service.getDetailAmountFactor(Guid.NewGuid(), null);
        Assert.Equal(0m, Value(summary, "Remained"));
        db.Accountancies.Add(Entry(second, AcEnum.واریزی, null));
        await db.SaveChangesAsync(Ct);
        summary = await service.getDetailAmountFactor(customer.Id, firstPf.Id);
        Assert.Null(Value(summary, "FacPayment"));
        Assert.Null(Value(summary, "Remained"));
    }

    [TaxationSqlFact]
    public async Task DealSupplyLookupKeepsParentFilterOnServer()
    {
        var counter = new PerformanceReadInterceptor();
        await using var db = new CRM.Infrastructures.Sql.CRMContextDb(
            new DbContextOptionsBuilder<CRM.Infrastructures.Sql.CRMContextDb>(options).AddInterceptors(counter).Options);
        var deal = new Deal { Id = Guid.NewGuid() };
        var other = new Deal { Id = Guid.NewGuid() };
        var pf = new PreFactor { Id = Guid.NewGuid(), DealId = deal.Id };
        var deleted = new PreFactor { Id = Guid.NewGuid(), DealId = deal.Id, IsDeleted = true };
        var outside = new PreFactor { Id = Guid.NewGuid(), DealId = other.Id };
        CRM.Core.Domain.Supplies.Entities.Supply Row(PreFactor parent, bool isDeleted = false) =>
            new() { Id = Guid.NewGuid(), PfId = parent.Id, IsDeleted = isDeleted };
        var visible = Row(pf);
        db.AddRange(deal, other, pf, deleted, outside, visible, Row(pf, true), Row(deleted), Row(outside));
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();
        var repo = new CRM.Infrastructures.Sql.Supplies.Repositories.SupplyQueryRepository(db, TaxationFixtureAccess.Instance);
        counter.Commands.Clear();
        var result = await repo.GetDealSuppliesAsync(deal.Id, Ct);
        Assert.Equal(CRM.Core.Domain.Supplies.Models.SupplyResultKind.Succeeded, result.Kind);
        Assert.Equal(visible.Id, Assert.Single(Assert.IsType<List<CRM.Core.Domain.Supplies.Entities.Supply>>(result.Data)).Id);
        Assert.Single(counter.Commands);
        Assert.Contains("[PreFactors]", counter.Commands[0]);
        Assert.Contains("[Supplies]", counter.Commands[0]);
    }

    [TaxationSqlFact]
    public async Task CashPageEnrichmentReadsOnlyReturnedMappingsAndSkipsEmptyPages()
    {
        var counter = new PerformanceReadInterceptor();
        await using var db = new CRM.Infrastructures.Sql.CRMContextDb(
            new DbContextOptionsBuilder<CRM.Infrastructures.Sql.CRMContextDb>(options).AddInterceptors(counter).Options);
        var center = new CRM.Core.Domain.Cashes.Entities.BaseCenterCash { Id = Guid.NewGuid(), Title = "Fixture center" };
        var title = new CRM.Core.Domain.Cashes.Entities.BaseCash { Id = Guid.NewGuid(), CostTitle = "Fixture title" };
        var actor = Guid.NewGuid().ToString();
        CRM.Core.Domain.Cashes.Entities.Cash Row(decimal amount) => new()
        {
            Id = Guid.NewGuid(), CostCenterId = center.Id, CostTitleId = title.Id,
            Amount = amount, UserCreatorID = actor, Status = CRM.Core.Domain.Cashes.Enums.CashStatusEnum.تایید_شده
        };
        var first = Row(10);
        var second = Row(20);
        var software1 = new CRM.Core.Domain.ExternalSoftwares.Entites.ExternalSoftware { Id = Guid.NewGuid(), Title = "Fixture A" };
        var software2 = new CRM.Core.Domain.ExternalSoftwares.Entites.ExternalSoftware { Id = Guid.NewGuid(), Title = "Fixture B" };
        db.AddRange(center, title, first, second, software1, software2);
        foreach (var (cash, software) in new[] { (first, software1), (second, software2) })
            db.ExternalMappings.Add(new()
            {
                Id = Guid.NewGuid(), EntityId = cash.Id, EntityName = "Cash", ExternalSoftwareId = software.Id,
                MapType = CRM.Core.Domain.ExternalSoftwares.Enums.ExternalMappingTypeEnum.تنخواه
            });
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();
        var repo = new CRM.Infrastructures.Sql.Cashes.Repositories.CashRepository(db, TaxationFixtureAccess.Instance);
        var filter = new QueryFilter(null, 0, 0, null, false, false, null, false, null, null, false, null);
        counter.Commands.Clear();
        var page = await repo.GetTableAsync(new("1", 0, 1, "amount", "asc", null), filter, actor, true, 0, Ct);
        var row = Assert.Single(page.Data);
        Assert.Equal(first.Id, row.Id);
        Assert.Equal("Fixture A", Assert.Single(row.ExternalSoftwareTitles));
        Assert.Single(counter.Commands.Where(sql => sql.Contains("[ExternalMappings]", StringComparison.OrdinalIgnoreCase)));
        counter.Commands.Clear();
        page = await repo.GetTableAsync(new("2", 1, 1, "amount", "asc", null), filter, actor, true, 0, Ct);
        row = Assert.Single(page.Data);
        Assert.Equal(second.Id, row.Id);
        Assert.Equal("Fixture B", Assert.Single(row.ExternalSoftwareTitles));
        counter.Commands.Clear();
        page = await repo.GetTableAsync(new("3", 2, 1, "amount", "asc", null), filter, actor, true, 0, Ct);
        Assert.Empty(page.Data);
        Assert.Equal(2, page.RecordsTotal);
        Assert.DoesNotContain(counter.Commands, sql => sql.Contains("[ExternalMappings]", StringComparison.OrdinalIgnoreCase)
            || sql.Contains("[CashOrderHeads]", StringComparison.OrdinalIgnoreCase));
    }

    private sealed class PerformanceReadInterceptor : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
    {
        public List<string> Commands { get; } = new();
        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
            System.Data.Common.DbCommand command, Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    [TaxationSqlFact]
    public async Task CartablePendingCounterCombinesExactApprovalScopesInOneSqlRead()
    {
        var counter = new PendingCountInterceptor();
        await using var db = new CRM.Infrastructures.Sql.CRMContextDb(
            new DbContextOptionsBuilder<CRM.Infrastructures.Sql.CRMContextDb>(options).AddInterceptors(counter).Options);
        var connection = new SqlConnectionStringBuilder(options.Extensions.OfType<RelationalOptionsExtension>().Single().ConnectionString);
        connection.InitialCatalog += "_Identity";
        await using var users = new UserContextDb(new DbContextOptionsBuilder<UserContextDb>().UseSqlServer(connection.ConnectionString).Options);
        await users.Database.EnsureCreatedAsync(Ct);
        var actor = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        var other = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        users.Users.AddRange(actor, other);
        var entity = new AccessEntity { Key = "PreFactor", DbContextName = "Fixture", ModelFullName = "PreFactor" };
        foreach (var action in new[] { "View", "ApproveTamin", "ApproveSales", "ApproveFinancial" })
            users.AccessUserPermissions.Add(new()
            {
                UserId = actor.Id, IsAllowed = true,
                Scope = action == "View" ? AccessScopes.Own : AccessScopes.All,
                AccessPermission = new() { AccessEntity = entity, Key = action, SupportsScope = true }
            });
        await users.SaveChangesAsync(Ct);
        PreFactor Row(int stage, string owner, bool deleted = false, bool acceptedFinancial = false) => new()
        {
            Id = Guid.NewGuid(), Pftype = stage, UserCreatorID = owner, IsDeleted = deleted,
            AcceptedFinancial = acceptedFinancial
        };
        db.PreFactors.AddRange(Row(1, actor.Id), Row(4, actor.Id), Row(5, actor.Id),
            Row(5, actor.Id, acceptedFinancial: true), Row(4, other.Id), Row(1, actor.Id, deleted: true), Row(2, actor.Id));
        await db.SaveChangesAsync(Ct);
        var scopes = new AccessScopeService(users);
        var access = new DocumentAccessService(new RuleSubject(actor.Id), scopes, db, new SalesDocumentAccess(scopes));
        var adapter = new CRM.EndPoint.FrontEnd.Security.DocumentAccessPolicy(access);
        var repository = new CRM.Infrastructures.Sql.RequestAmounts.Repositories.RequestAmountRepository(db, access);
        var service = new CRM.EndPoint.FrontEnd.Services.Service(db, null!, null!, null!, new RuleSubject(actor.Id), adapter, repository);
        counter.Commands = 0;
        var result = await service.GetCartableCountObj(actor, Ct);
        Assert.Equal(3, result.PreFactorCount);
        Assert.Equal(1, counter.Commands);
    }

    private sealed class PendingCountInterceptor : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
    {
        public int Commands { get; set; }
        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
            System.Data.Common.DbCommand command, Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("COUNT(", StringComparison.OrdinalIgnoreCase) &&
                command.CommandText.Contains("[PreFactors]", StringComparison.OrdinalIgnoreCase)) Commands++;
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    [TaxationSqlFact]
    public async Task UnifiedRequestAmountQueueUsesViewScopeAndStableFilteredPaging()
    {
        await using var db = Open();
        var connection = new SqlConnectionStringBuilder(options.Extensions.OfType<RelationalOptionsExtension>().Single().ConnectionString);
        connection.InitialCatalog += "_Identity";
        await using var users = new UserContextDb(new DbContextOptionsBuilder<UserContextDb>().UseSqlServer(connection.ConnectionString).Options);
        await users.Database.EnsureCreatedAsync(Ct);
        var actor = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        var other = new AppUser { Id = Guid.NewGuid().ToString(), IsEmployee = true };
        users.Users.AddRange(actor, other);
        var entity = new AccessEntity { Key = "RequestAmount", DbContextName = "Fixture", ModelFullName = "RequestAmount" };
        var view = new AccessUserPermission
        {
            UserId = actor.Id, IsAllowed = true, Scope = AccessScopes.Own,
            AccessPermission = new() { AccessEntity = entity, Key = "View", SupportsScope = true }
        };
        var approve = new AccessUserPermission
        {
            UserId = actor.Id, IsAllowed = true, Scope = AccessScopes.All,
            AccessPermission = new() { AccessEntity = entity, Key = "Approve", SupportsScope = true }
        };
        users.AccessUserPermissions.AddRange(view, approve);
        await users.SaveChangesAsync(Ct);

        CRM.Core.Domain.RequestAmounts.Entities.RequestAmount Row(string owner, int status, int kind) => new()
        {
            Id = Guid.NewGuid(), UserCreatorID = owner, UserCreator = "Queue user",
            RequestAmountType = (CRM.Core.Domain.RequestAmounts.Enums.RequestAmountTypeEnum)kind,
            RequestStatus = (CRM.Core.Domain.RequestAmounts.Enums.RequestStatusEnum)status,
            Description = "queue sample", Amount = 100, AcceptedAmount = 100,
            CreateDate = new DateTime(2026, 12, 1)
        };
        var pending = Enumerable.Range(0, 51).Select(_ => Row(actor.Id, 1, 4)).ToArray();
        var excluded = Row(other.Id, 1, 4);
        var draft = Row(actor.Id, 0, 4);
        var financeDispatch = Row(actor.Id, 2, 4);
        var paid = Row(actor.Id, 4, 4);
        var payment = Row(actor.Id, 3, 4);
        var differentType = Row(actor.Id, 1, 5);
        var inaccessibleCashier = Row(actor.Id, 1, 3);
        inaccessibleCashier.TargetPersonId = Guid.NewGuid();
        var deleted = Row(actor.Id, 1, 4);
        deleted.IsDeleted = true;
        db.RequestAmounts.AddRange(pending);
        db.RequestAmounts.AddRange(excluded, draft, financeDispatch, paid, payment, differentType, inaccessibleCashier, deleted);
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();

        var scopes = new AccessScopeService(users);
        var access = new DocumentAccessService(new RuleSubject(actor.Id), scopes, db, new SalesDocumentAccess(scopes));
        Assert.True((await access.GetCartableAccessAsync(Ct)).RequestAmount);
        var repo = new CRM.Infrastructures.Sql.RequestAmounts.Repositories.RequestAmountRepository(db, access);
        var kind = CRM.Core.Domain.RequestAmounts.Enums.RequestAmountTypeEnum.بابت_بدهی;
        var first = await repo.GetListAsync(1, "queue sample", 0, null, actor.Id, false, Ct, kind, 1);
        var second = await repo.GetListAsync(1, "queue sample", 0, null, actor.Id, false, Ct, kind, 99);
        Assert.Equal(50, first.PageSize);
        Assert.Equal(52, first.TotalCount);
        Assert.Equal(55, first.FilterCounts[-1]);
        Assert.Equal(52, first.FilterCounts[1]);
        Assert.Equal(1, first.FilterCounts[2]);
        Assert.Equal(1, first.FilterCounts[3]);
        Assert.Equal(50, first.Data.Count);
        Assert.Equal(2, second.Page);
        Assert.Equal(2, second.Data.Count);
        Assert.Empty(first.Data.Select(row => row.RequestAmount.Id).Intersect(second.Data.Select(row => row.RequestAmount.Id)));
        Assert.True(first.Data.Concat(second.Data).Select(row => row.RequestAmount.Id).ToHashSet()
            .SetEquals(pending.Select(row => row.Id).Append(financeDispatch.Id)));
        var allowed = await access.AllowedIdsAsync("RequestAmount", "Approve", [pending[0].Id, excluded.Id, deleted.Id], Ct);
        Assert.True(allowed.SetEquals(new[] { pending[0].Id }));
        var filter = new QueryFilter(null, 0, 0, null, true, false, null, true,
            new DateTime(2026, 12, 1), new DateTime(2026, 12, 2).AddTicks(-1), true, actor.Id);
        var filtered = await repo.GetListAsync(-1, null, 0, null, actor.Id, false, Ct, kind, 1, filter);
        Assert.Equal(55, filtered.TotalCount);
        Assert.All(first.Data, row =>
        {
            Assert.NotNull(row.SupplyFactorSerials);
            Assert.NotNull(row.OrderHeadSerials);
            Assert.NotNull(row.CustomerNames);
            Assert.Equal(0m, row.SupplierDebt);
        });
        // Only visible and actionable approval rows; finance dispatch requires its own grant.
        Assert.Equal(52, await repo.GetPendingCartableCountAsync(Ct));
        users.AccessUserPermissions.Add(new()
        {
            UserId = actor.Id, IsAllowed = true, Scope = AccessScopes.All,
            AccessPermission = new() { AccessEntity = entity, Key = "ChangeStatus", SupportsScope = true }
        });
        await users.SaveChangesAsync(Ct);
        var dispatchScopes = new AccessScopeService(users);
        var dispatchAccess = new DocumentAccessService(new RuleSubject(actor.Id), dispatchScopes, db, new SalesDocumentAccess(dispatchScopes));
        var dispatchRepo = new CRM.Infrastructures.Sql.RequestAmounts.Repositories.RequestAmountRepository(db, dispatchAccess);
        Assert.Equal(53, await dispatchRepo.GetPendingCartableCountAsync(Ct));
        view.IsAllowed = false;
        await users.SaveChangesAsync(Ct);
        var deniedScopes = new AccessScopeService(users);
        var denied = new DocumentAccessService(new RuleSubject(actor.Id), deniedScopes, db, new SalesDocumentAccess(deniedScopes));
        Assert.False((await denied.GetCartableAccessAsync(Ct)).RequestAmount);
        var deniedRepo = new CRM.Infrastructures.Sql.RequestAmounts.Repositories.RequestAmountRepository(db, denied);
        var hidden = await deniedRepo.GetListAsync(-1, null, 0, null, actor.Id, false, Ct, kind, 1);
        Assert.Empty(hidden.Data);
        Assert.Equal(0, await deniedRepo.GetPendingCartableCountAsync(Ct));
        Assert.All(hidden.FilterCounts.Values, count => Assert.Equal(0, count));
    }

    private sealed record RuleSubject(string UserId) : IAccessSubject
    {
        public bool IsAuthenticated => true;
    }
}
