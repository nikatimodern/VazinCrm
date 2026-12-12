-- UserConnection only. Preview with @Apply = 0, then apply on the reviewed database.
-- Keep the six independent permissions and their existing role/user assignments.
-- Remove 30 former typed keys and the three legacy generic Attachment keys.
-- No attachment files, CRM rows, parent permissions or access history are changed.
-- Existing six IDs, assignments, scopes, selected owners, explicit denies and stored rules are preserved.
-- Stop on unexpected keys or surviving rule dependencies; never silently rewrite them.
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @ExpectedDatabase sysname = N'SimuUserDb';
DECLARE @Apply bit = 0;

IF DB_NAME() <> @ExpectedDatabase
    THROW 51290, 'Select the verified UserConnection database and set @ExpectedDatabase.', 1;

IF COL_LENGTH(N'dbo.AccessPermissions', N'RuleSettings') IS NULL OR
   COL_LENGTH(N'dbo.AccessPermissions', N'GrantToAllAccounts') IS NULL OR
   OBJECT_ID(N'dbo.AccessRolePermissions', N'U') IS NULL OR
   OBJECT_ID(N'dbo.AccessUserPermissions', N'U') IS NULL OR
   OBJECT_ID(N'dbo.AccessUserScopeMembers', N'U') IS NULL
    THROW 51291, 'Expected current UserConnection access catalog schema was not found.', 1;

DECLARE @Keep TABLE (PermissionKey nvarchar(64) PRIMARY KEY, Title nvarchar(150) NOT NULL, SupportsScope bit NOT NULL);
INSERT @Keep VALUES
    (N'View_AcceptedCusPreFactor', N'مشاهدهٔ پیوست تأیید دستی پیش‌فاکتور',1),
    (N'Create_AcceptedCusPreFactor', N'ثبت پیوست تأیید دستی پیش‌فاکتور',1),
    (N'Delete_AcceptedCusPreFactor', N'حذف پیوست تأیید دستی پیش‌فاکتور',1),
    (N'View_Chat', N'مشاهدهٔ پیوست پیام',0),
    (N'Create_Chat', N'ثبت پیوست پیام',0),
    (N'Delete_Chat', N'حذف پیوست پیام',0);

DECLARE @Retire TABLE (PermissionKey nvarchar(64) PRIMARY KEY);
INSERT @Retire VALUES (N'View'), (N'Create'), (N'Delete');
INSERT @Retire
SELECT action.[Key] + N'_' + attachment.[Key]
FROM (VALUES (N'View'), (N'Create'), (N'Delete')) action([Key])
CROSS JOIN (VALUES
    (N'DocPayFactor'), (N'ContractAttach'), (N'DocPayPreFactor'), (N'UploadCustomerPf'), (N'UploadSalesExpertPf'),
    (N'SupplyFactor'), (N'Payment'), (N'Cash'), (N'requestAmount'), (N'transfer')
) attachment([Key]);

BEGIN TRY
    IF @Apply = 1
    BEGIN
        BEGIN TRANSACTION;
        DECLARE @LockResult int;
        EXEC @LockResult = sys.sp_getapplock @Resource = N'AccLevel.AttachmentRegistration',
            @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 10000;
        IF @LockResult < 0 THROW 51295, 'Could not acquire Attachment registration lock.', 1;
    END;

    DECLARE @Entity uniqueidentifier;
    IF @Apply = 1
        SELECT @Entity = Id FROM dbo.AccessEntities WITH (UPDLOCK, HOLDLOCK) WHERE [Key] = N'Attachment' AND IsActive = 1;
    ELSE
        SELECT @Entity = Id FROM dbo.AccessEntities WHERE [Key] = N'Attachment' AND IsActive = 1;

    IF @Entity IS NULL THROW 51292, 'Register and activate the Attachment entity first.', 1;

    DECLARE @Obsolete TABLE (Id uniqueidentifier PRIMARY KEY, PermissionKey nvarchar(64) NOT NULL);
    INSERT @Obsolete SELECT p.Id, p.[Key] FROM dbo.AccessPermissions p
    JOIN @Retire m ON m.PermissionKey = p.[Key]
    WHERE p.AccessEntityId = @Entity;

    DECLARE @Dependencies TABLE (EntityKey nvarchar(64), PermissionKey nvarchar(64), TargetKey nvarchar(64));
    INSERT @Dependencies
    SELECT e.[Key], p.[Key], d.TargetKey
    FROM dbo.AccessPermissions p
    JOIN dbo.AccessEntities e ON e.Id = p.AccessEntityId
    CROSS APPLY OPENJSON(CASE WHEN ISJSON(p.RuleSettings) = 1 THEN p.RuleSettings END, '$.Dependencies')
        WITH (TargetEntity nvarchar(64) '$.Target.Entity', TargetKey nvarchar(64) '$.Target.Action') d
    JOIN @Retire o ON o.PermissionKey = d.TargetKey
    WHERE d.TargetEntity = N'Attachment' AND NOT EXISTS (SELECT 1 FROM @Obsolete self WHERE self.Id = p.Id);

    DECLARE @Unexpected TABLE (PermissionKey nvarchar(128) PRIMARY KEY);
    INSERT @Unexpected
    SELECT p.[Key] FROM dbo.AccessPermissions p
    WHERE p.AccessEntityId = @Entity
      AND NOT EXISTS (SELECT 1 FROM @Keep k WHERE k.PermissionKey = p.[Key])
      AND NOT EXISTS (SELECT 1 FROM @Retire k WHERE k.PermissionKey = p.[Key]);

    IF @Apply = 0 OR EXISTS (SELECT 1 FROM @Dependencies)
        SELECT EntityKey, PermissionKey, TargetKey AS RetiredDependency FROM @Dependencies;

    IF @Apply = 0 OR EXISTS (SELECT 1 FROM @Unexpected)
        SELECT PermissionKey AS UnexpectedPermission FROM @Unexpected;

    IF @Apply = 0
    BEGIN
        SELECT DB_NAME() AS DatabaseName, @Apply AS Applied, o.PermissionKey,
            (SELECT COUNT(*) FROM dbo.AccessRolePermissions r WHERE r.AccessPermissionId = o.Id) AS RoleGrantsToRemove,
            (SELECT COUNT(*) FROM dbo.AccessUserPermissions u WHERE u.AccessPermissionId = o.Id) AS UserOverridesToRemove,
            (SELECT COUNT(*) FROM dbo.AccessUserScopeMembers m WHERE m.AccessPermissionId = o.Id) AS SelectedOwnersToRemove
        FROM @Obsolete o ORDER BY o.PermissionKey;

        SELECT k.PermissionKey, p.IsActive, p.SupportsScope,
            (SELECT COUNT(*) FROM dbo.AccessRolePermissions r WHERE r.AccessPermissionId = p.Id) AS RoleGrantsToKeep,
            (SELECT COUNT(*) FROM dbo.AccessUserPermissions u WHERE u.AccessPermissionId = p.Id) AS UserOverridesToKeep,
            (SELECT COUNT(*) FROM dbo.AccessUserScopeMembers m WHERE m.AccessPermissionId = p.Id) AS SelectedOwnersToKeep
        FROM @Keep k LEFT JOIN dbo.AccessPermissions p ON p.AccessEntityId = @Entity AND p.[Key] = k.PermissionKey
        ORDER BY k.PermissionKey;
        RETURN;
    END;

    IF EXISTS (SELECT 1 FROM @Dependencies)
        THROW 51293, 'Resolve saved rules that depend on the obsolete attachment keys before cleanup.', 1;
    IF EXISTS (SELECT 1 FROM @Unexpected)
        THROW 51296, 'Unexpected Attachment permission keys exist. Review them before cleanup.', 1;

    IF EXISTS (SELECT 1 FROM dbo.AccessPermissions p JOIN @Keep k ON k.PermissionKey = p.[Key]
        WHERE p.AccessEntityId = @Entity AND (p.IsActive = 0 OR p.SupportsScope <> k.SupportsScope OR p.GrantToAllAccounts = 1))
        THROW 51294, 'Review incompatible retained permissions. For scoped Chat permissions run ConfigureChatAttachmentPermissions.sql first.', 1;

    DELETE m FROM dbo.AccessUserScopeMembers m JOIN @Obsolete o ON o.Id = m.AccessPermissionId;
    DELETE u FROM dbo.AccessUserPermissions u JOIN @Obsolete o ON o.Id = u.AccessPermissionId;
    DELETE r FROM dbo.AccessRolePermissions r JOIN @Obsolete o ON o.Id = r.AccessPermissionId;
    DELETE p FROM dbo.AccessPermissions p JOIN @Obsolete o ON o.Id = p.Id;

    INSERT dbo.AccessPermissions (Id, AccessEntityId, [Key], Title, [Description], IsActive, SupportsScope, GrantToAllAccounts, CreatedAtUtc)
    SELECT NEWID(), @Entity, k.PermissionKey, k.Title, k.Title, 1, k.SupportsScope, 0, SYSUTCDATETIME()
    FROM @Keep k WHERE NOT EXISTS (SELECT 1 FROM dbo.AccessPermissions p
        WHERE p.AccessEntityId = @Entity AND p.[Key] = k.PermissionKey);

    IF (SELECT COUNT(*) FROM dbo.AccessPermissions WHERE AccessEntityId = @Entity) <> 6
        THROW 51297, 'Expected exactly six Attachment permissions. All changes will be rolled back.', 1;

    COMMIT TRANSACTION;
    SELECT DB_NAME() AS DatabaseName, (SELECT COUNT(*) FROM @Obsolete) AS RemovedPermissions,
           (SELECT COUNT(*) FROM dbo.AccessPermissions p JOIN @Keep k ON k.PermissionKey = p.[Key]
            WHERE p.AccessEntityId = @Entity) AS KeptPermissions;
    SELECT p.Id, p.[Key] AS PermissionKey, p.IsActive, p.SupportsScope,
           (SELECT COUNT(*) FROM dbo.AccessRolePermissions r WHERE r.AccessPermissionId = p.Id) AS RoleGrantsKept,
           (SELECT COUNT(*) FROM dbo.AccessUserPermissions u WHERE u.AccessPermissionId = p.Id) AS UserOverridesKept,
           (SELECT COUNT(*) FROM dbo.AccessUserScopeMembers m WHERE m.AccessPermissionId = p.Id) AS SelectedOwnersKept
    FROM dbo.AccessPermissions p WHERE p.AccessEntityId = @Entity ORDER BY p.[Key];
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
