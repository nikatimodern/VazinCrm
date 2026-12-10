-- UserConnection only. Preview with @Apply = 0, then apply on the reviewed database.
-- Keep the six independent permissions and their existing role/user assignments.
-- Remove 30 former typed keys and the three legacy generic Attachment keys.
-- No attachment files, CRM rows or parent permissions are changed.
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

DECLARE @Keep TABLE (PermissionKey nvarchar(64) PRIMARY KEY, Title nvarchar(150) NOT NULL);
INSERT @Keep VALUES
    (N'View_AcceptedCusPreFactor', N'مشاهدهٔ پیوست تأیید دستی پیش‌فاکتور'),
    (N'Create_AcceptedCusPreFactor', N'ثبت پیوست تأیید دستی پیش‌فاکتور'),
    (N'Delete_AcceptedCusPreFactor', N'حذف پیوست تأیید دستی پیش‌فاکتور'),
    (N'View_Chat', N'مشاهدهٔ پیوست پیام'),
    (N'Create_Chat', N'ثبت پیوست پیام'),
    (N'Delete_Chat', N'حذف پیوست پیام');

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
    IF @Apply = 1 BEGIN TRANSACTION;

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
    JOIN @Obsolete o ON o.PermissionKey = d.TargetKey
    WHERE d.TargetEntity = N'Attachment' AND NOT EXISTS (SELECT 1 FROM @Obsolete self WHERE self.Id = p.Id);

    IF @Apply = 0 OR EXISTS (SELECT 1 FROM @Dependencies)
        SELECT EntityKey, PermissionKey, TargetKey AS RetiredDependency FROM @Dependencies;

    IF @Apply = 0
    BEGIN
        SELECT DB_NAME() AS DatabaseName, @Apply AS Applied, o.PermissionKey,
            (SELECT COUNT(*) FROM dbo.AccessRolePermissions r WHERE r.AccessPermissionId = o.Id) AS RoleGrantsToRemove,
            (SELECT COUNT(*) FROM dbo.AccessUserPermissions u WHERE u.AccessPermissionId = o.Id) AS UserOverridesToRemove
        FROM @Obsolete o ORDER BY o.PermissionKey;

        SELECT k.PermissionKey, p.IsActive, p.SupportsScope,
            (SELECT COUNT(*) FROM dbo.AccessRolePermissions r WHERE r.AccessPermissionId = p.Id) AS RoleGrantsToKeep,
            (SELECT COUNT(*) FROM dbo.AccessUserPermissions u WHERE u.AccessPermissionId = p.Id) AS UserOverridesToKeep
        FROM @Keep k LEFT JOIN dbo.AccessPermissions p ON p.AccessEntityId = @Entity AND p.[Key] = k.PermissionKey
        ORDER BY k.PermissionKey;
        RETURN;
    END;

    IF EXISTS (SELECT 1 FROM @Dependencies)
        THROW 51293, 'Resolve saved rules that depend on the obsolete attachment keys before cleanup.', 1;

    IF EXISTS (SELECT 1 FROM dbo.AccessPermissions p JOIN @Keep k ON k.PermissionKey = p.[Key]
        WHERE p.AccessEntityId = @Entity AND (p.SupportsScope = 0 OR p.GrantToAllAccounts = 1))
        THROW 51294, 'Review incompatible scope or universal grants on the six retained permissions.', 1;

    DELETE m FROM dbo.AccessUserScopeMembers m JOIN @Obsolete o ON o.Id = m.AccessPermissionId;
    DELETE u FROM dbo.AccessUserPermissions u JOIN @Obsolete o ON o.Id = u.AccessPermissionId;
    DELETE r FROM dbo.AccessRolePermissions r JOIN @Obsolete o ON o.Id = r.AccessPermissionId;
    DELETE p FROM dbo.AccessPermissions p JOIN @Obsolete o ON o.Id = p.Id;

    INSERT dbo.AccessPermissions (Id, AccessEntityId, [Key], Title, [Description], IsActive, SupportsScope, GrantToAllAccounts, CreatedAtUtc)
    SELECT NEWID(), @Entity, k.PermissionKey, k.Title, k.Title, 1, 1, 0, SYSUTCDATETIME()
    FROM @Keep k WHERE NOT EXISTS (SELECT 1 FROM dbo.AccessPermissions p
        WHERE p.AccessEntityId = @Entity AND p.[Key] = k.PermissionKey);

    COMMIT TRANSACTION;
    SELECT DB_NAME() AS DatabaseName, (SELECT COUNT(*) FROM @Obsolete) AS RemovedPermissions,
           (SELECT COUNT(*) FROM dbo.AccessPermissions p JOIN @Keep k ON k.PermissionKey = p.[Key]
            WHERE p.AccessEntityId = @Entity) AS KeptPermissions;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
