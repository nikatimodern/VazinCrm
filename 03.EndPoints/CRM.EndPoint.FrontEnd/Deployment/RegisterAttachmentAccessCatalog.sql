-- Attachment (entity 49), UserConnection only, after the permission-rule and published-read migrations.
-- STAGING: do not apply to a live environment before Attachment UI and integration acceptance.
-- Default preview is read-only. No role, user or global grants are created or widened.
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @Apply bit = 0;
DECLARE @ExpectedDatabase sysname = NULL; -- Required when @Apply = 1.
DECLARE @Model nvarchar(512) = N'CRM.Core.Domain.Attachments.Entities.Attachment';

IF OBJECT_ID(N'dbo.AspNetUsers', N'U') IS NULL
 OR OBJECT_ID(N'dbo.AccessEntities', N'U') IS NULL
 OR COL_LENGTH(N'dbo.AccessPermissions', N'RuleSettings') IS NULL
 OR COL_LENGTH(N'dbo.AccessPermissions', N'GrantToAllAccounts') IS NULL
 OR COL_LENGTH(N'dbo.AccessUserPermissions', N'ConditionSettings') IS NULL
 OR COL_LENGTH(N'dbo.AccessRolePermissions', N'ConditionSettings') IS NULL
    THROW 51149, 'Expected current UserConnection access catalog schema was not found.', 1;

DECLARE @Permissions TABLE ([Key] nvarchar(128) PRIMARY KEY, Title nvarchar(256), [Description] nvarchar(512), SupportsScope bit NOT NULL);
INSERT INTO @Permissions VALUES
(N'View_AcceptedCusPreFactor', N'مشاهدهٔ پیوست تأیید دستی پیش‌فاکتور', N'مشاهدهٔ پیوست تأیید دستی پیش‌فاکتور',1),
(N'Create_AcceptedCusPreFactor', N'ثبت پیوست تأیید دستی پیش‌فاکتور', N'ثبت پیوست تأیید دستی پیش‌فاکتور',1),
(N'Delete_AcceptedCusPreFactor', N'حذف پیوست تأیید دستی پیش‌فاکتور', N'حذف پیوست تأیید دستی پیش‌فاکتور',1),
(N'View_Chat', N'مشاهدهٔ پیوست پیام', N'مشاهدهٔ پیوست پیام',0),
(N'Create_Chat', N'ثبت پیوست پیام', N'ثبت پیوست پیام',0),
(N'Delete_Chat', N'حذف پیوست پیام', N'حذف پیوست پیام',0);

IF @Apply = 1 AND (@ExpectedDatabase IS NULL OR DB_NAME() <> @ExpectedDatabase)
    THROW 51149, 'Set @ExpectedDatabase to the exact reviewed UserConnection database name.', 1;

IF @Apply = 0
BEGIN
    SELECT DB_NAME() AS DatabaseName, N'Attachment' AS EntityKey, e.Id AS ExistingEntityId, e.IsActive
    FROM (VALUES (1)) v(n) LEFT JOIN dbo.AccessEntities e ON e.[Key] = N'Attachment';
    SELECT p.*, existing.Id AS ExistingPermissionId, existing.IsActive, existing.SupportsScope, existing.GrantToAllAccounts
    FROM @Permissions p
    LEFT JOIN dbo.AccessEntities e ON e.[Key] = N'Attachment'
    LEFT JOIN dbo.AccessPermissions existing ON existing.AccessEntityId = e.Id AND existing.[Key] = p.[Key];
    SELECT e.[Key] AS ParentEntity, p.[Key] AS ParentPermission,
        (SELECT COUNT(*) FROM dbo.AccessRolePermissions g WHERE g.AccessPermissionId = p.Id) AS RoleAssignments,
        (SELECT COUNT(*) FROM dbo.AccessUserPermissions g WHERE g.AccessPermissionId = p.Id AND g.IsAllowed = 1) AS PersonalGrants,
        (SELECT COUNT(*) FROM dbo.AccessUserPermissions g WHERE g.AccessPermissionId = p.Id AND g.IsAllowed = 0) AS PersonalDenials
    FROM dbo.AccessEntities e JOIN dbo.AccessPermissions p ON p.AccessEntityId = e.Id
    WHERE e.[Key] IN (N'PreFactor', N'Factor', N'Accountancy', N'Contract', N'Chat', N'SupplyFactor',
        N'Payment', N'Cash', N'RequestAmount', N'Transfer') AND p.[Key] IN (N'View', N'Create', N'Edit', N'Delete')
    ORDER BY e.[Key], p.[Key];
    PRINT N'PREVIEW ONLY. No changes. Review and assign the new permissions separately after validation.';
    RETURN;
END;

BEGIN TRY
    BEGIN TRANSACTION;
    DECLARE @LockResult int;
    EXEC @LockResult = sys.sp_getapplock @Resource = N'AccLevel.AttachmentRegistration',
        @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 10000;
    IF @LockResult < 0 THROW 51149, 'Could not acquire Attachment registration lock.', 1;
    IF EXISTS (SELECT 1 FROM dbo.AccessEntities WHERE ([Key] = N'Attachment' OR
        (DbContextName = N'CRMContextDb' AND ModelFullName = @Model)) AND
        ([Key] <> N'Attachment' OR DbContextName <> N'CRMContextDb' OR ModelFullName <> @Model))
        THROW 51149, 'Attachment key/model collision.', 1;

    IF NOT EXISTS (SELECT 1 FROM dbo.AccessEntities WHERE [Key] = N'Attachment')
        INSERT dbo.AccessEntities (Id, [Key], Title, [Description], DbContextName, ModelFullName, IsActive, CreatedAtUtc)
        VALUES (NEWID(), N'Attachment', N'پیوست‌ها', N'مدیریت مستقل پیوست‌ها با کنترل دسترسی سند والد',
            N'CRMContextDb', @Model, 1, SYSUTCDATETIME());

    DECLARE @Entity uniqueidentifier = (SELECT Id FROM dbo.AccessEntities WHERE [Key] = N'Attachment');
    IF EXISTS (SELECT 1 FROM dbo.AccessEntities WHERE Id = @Entity AND IsActive = 0)
        THROW 51149, 'Attachment entity is inactive; review before changing it.', 1;
    IF EXISTS (SELECT 1 FROM dbo.AccessPermissions p JOIN @Permissions v ON v.[Key] = p.[Key]
        WHERE p.AccessEntityId = @Entity AND (p.IsActive = 0 OR p.SupportsScope <> v.SupportsScope OR p.GrantToAllAccounts = 1))
        THROW 51149, 'Existing Attachment permission has incompatible settings. For scoped Chat permissions run ConfigureChatAttachmentPermissions.sql first.', 1;

    INSERT dbo.AccessPermissions (Id, AccessEntityId, [Key], Title, [Description], IsActive, SupportsScope, GrantToAllAccounts, CreatedAtUtc)
    SELECT NEWID(), @Entity, v.[Key], v.Title, v.[Description], 1, v.SupportsScope, 0, SYSUTCDATETIME()
    FROM @Permissions v WHERE NOT EXISTS (SELECT 1 FROM dbo.AccessPermissions p
        WHERE p.AccessEntityId = @Entity AND p.[Key] = v.[Key]);

    COMMIT TRANSACTION;
    SELECT DB_NAME() AS DatabaseName, e.[Key] AS EntityKey, p.[Key] AS PermissionKey, p.SupportsScope,
        p.GrantToAllAccounts, p.IsActive
    FROM dbo.AccessEntities e JOIN dbo.AccessPermissions p ON p.AccessEntityId = e.Id
    WHERE e.Id = @Entity AND p.[Key] IN (SELECT [Key] FROM @Permissions) ORDER BY p.[Key];
    PRINT N'Registered or already present. Existing grants preserved. No new grants assigned.';
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
