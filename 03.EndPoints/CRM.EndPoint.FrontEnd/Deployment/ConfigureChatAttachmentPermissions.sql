-- UserConnection only. Preview first; set @Apply = 1 after reviewing the database and assignments.
-- All existing roles receive these three binary permissions, not access to other users' conversations.
-- Existing explicit personal denies, rule settings, and assignment conditions are preserved.
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @ExpectedDatabase sysname = N'SimuUserDb';
DECLARE @Apply bit = 0;

IF DB_NAME() <> @ExpectedDatabase
    THROW 51298, 'Select the verified UserConnection database and set @ExpectedDatabase.', 1;

IF OBJECT_ID(N'dbo.AspNetRoles', N'U') IS NULL
 OR OBJECT_ID(N'dbo.AccessEntities', N'U') IS NULL
 OR COL_LENGTH(N'dbo.AccessPermissions', N'SupportsScope') IS NULL
 OR COL_LENGTH(N'dbo.AccessPermissions', N'GrantToAllAccounts') IS NULL
 OR COL_LENGTH(N'dbo.AccessRolePermissions', N'ConditionSettings') IS NULL
 OR COL_LENGTH(N'dbo.AccessUserPermissions', N'ConditionSettings') IS NULL
 OR OBJECT_ID(N'dbo.AccessUserScopeMembers', N'U') IS NULL
    THROW 51299, 'Expected current UserConnection access catalog schema was not found.', 1;

DECLARE @Keys TABLE (PermissionKey nvarchar(64) PRIMARY KEY, Title nvarchar(150) NOT NULL);
INSERT @Keys VALUES
    (N'View_Chat', N'مشاهدهٔ پیوست پیام'),
    (N'Create_Chat', N'ثبت پیوست پیام'),
    (N'Delete_Chat', N'حذف پیوست پیام');

BEGIN TRY
    IF @Apply = 1
    BEGIN
        BEGIN TRANSACTION;
        DECLARE @LockResult int;
        EXEC @LockResult = sys.sp_getapplock @Resource = N'AccLevel.AttachmentRegistration',
            @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 10000;
        IF @LockResult < 0 THROW 51300, 'Could not acquire Attachment registration lock.', 1;
    END;

    DECLARE @Entity uniqueidentifier;
    IF @Apply = 1
        SELECT @Entity = Id FROM dbo.AccessEntities WITH (UPDLOCK, HOLDLOCK)
        WHERE [Key] = N'Attachment' AND IsActive = 1;
    ELSE
        SELECT @Entity = Id FROM dbo.AccessEntities WHERE [Key] = N'Attachment' AND IsActive = 1;
    IF @Entity IS NULL THROW 51301, 'Register and activate Attachment first.', 1;

    IF @Apply = 0
    BEGIN
        SELECT DB_NAME() AS DatabaseName, @Apply AS Applied, k.PermissionKey, p.Id AS ExistingPermissionId,
            p.IsActive, p.SupportsScope, p.GrantToAllAccounts,
            (SELECT COUNT(*) FROM dbo.AspNetRoles) AS TargetRoles,
            (SELECT COUNT(*) FROM dbo.AccessRolePermissions g WHERE g.AccessPermissionId = p.Id) AS ExistingRoleGrants,
            (SELECT COUNT(*) FROM dbo.AccessUserPermissions g WHERE g.AccessPermissionId = p.Id AND g.IsAllowed = 1) AS PersonalAllowsToNormalize,
            (SELECT COUNT(*) FROM dbo.AccessUserPermissions g WHERE g.AccessPermissionId = p.Id AND g.IsAllowed = 0) AS PersonalDeniesPreserved,
            (SELECT COUNT(*) FROM dbo.AccessUserScopeMembers m WHERE m.AccessPermissionId = p.Id) AS ObsoleteSelectedOwners
        FROM @Keys k LEFT JOIN dbo.AccessPermissions p ON p.AccessEntityId = @Entity AND p.[Key] = k.PermissionKey
        ORDER BY k.PermissionKey;

        SELECT r.Name AS RoleName, k.PermissionKey, g.Scope AS ExistingScope,
            CAST(CASE WHEN g.ConditionSettings IS NULL THEN 0 ELSE 1 END AS bit) AS HasExistingConditions
        FROM dbo.AspNetRoles r CROSS JOIN @Keys k
        LEFT JOIN dbo.AccessPermissions p ON p.AccessEntityId = @Entity AND p.[Key] = k.PermissionKey
        LEFT JOIN dbo.AccessRolePermissions g ON g.RoleId = r.Id AND g.AccessPermissionId = p.Id
        ORDER BY r.Name, k.PermissionKey;
        RETURN;
    END;

    IF EXISTS (SELECT 1 FROM dbo.AccessPermissions p JOIN @Keys k ON k.PermissionKey = p.[Key]
        WHERE p.AccessEntityId = @Entity AND p.GrantToAllAccounts = 1)
        THROW 51302, 'Review unexpected universal grants before assigning roles.', 1;

    INSERT dbo.AccessPermissions (Id, AccessEntityId, [Key], Title, [Description], IsActive, SupportsScope, GrantToAllAccounts, CreatedAtUtc)
    SELECT NEWID(), @Entity, k.PermissionKey, k.Title, k.Title, 1, 0, 0, SYSUTCDATETIME()
    FROM @Keys k WHERE NOT EXISTS (SELECT 1 FROM dbo.AccessPermissions p
        WHERE p.AccessEntityId = @Entity AND p.[Key] = k.PermissionKey);

    DECLARE @Targets TABLE (Id uniqueidentifier PRIMARY KEY);
    INSERT @Targets SELECT p.Id FROM dbo.AccessPermissions p JOIN @Keys k ON k.PermissionKey = p.[Key]
    WHERE p.AccessEntityId = @Entity;
    IF (SELECT COUNT(*) FROM @Targets) <> 3 THROW 51303, 'Expected exactly three Chat attachment permissions.', 1;

    UPDATE p SET SupportsScope = 0, IsActive = 1
    FROM dbo.AccessPermissions p JOIN @Targets t ON t.Id = p.Id
    WHERE p.SupportsScope <> 0 OR p.IsActive <> 1;

    -- All=2 is the stored enabled value for permissions without scope.
    UPDATE g SET Scope = 2
    FROM dbo.AccessRolePermissions g JOIN @Targets t ON t.Id = g.AccessPermissionId
    WHERE g.Scope <> 2;

    INSERT dbo.AccessRolePermissions (RoleId, AccessPermissionId, Scope, ConditionSettings)
    SELECT r.Id, t.Id, 2, NULL FROM dbo.AspNetRoles r CROSS JOIN @Targets t
    WHERE NOT EXISTS (SELECT 1 FROM dbo.AccessRolePermissions g WITH (UPDLOCK, HOLDLOCK)
        WHERE g.RoleId = r.Id AND g.AccessPermissionId = t.Id);

    UPDATE g SET Scope = 2
    FROM dbo.AccessUserPermissions g JOIN @Targets t ON t.Id = g.AccessPermissionId
    WHERE g.IsAllowed = 1 AND g.Scope <> 2;

    -- Explicit personal denies stay denied; only meaningless selection rows are removed.
    DELETE m FROM dbo.AccessUserScopeMembers m JOIN @Targets t ON t.Id = m.AccessPermissionId;

    IF EXISTS (SELECT 1 FROM dbo.AspNetRoles r CROSS JOIN @Targets t
        WHERE NOT EXISTS (SELECT 1 FROM dbo.AccessRolePermissions g
            WHERE g.RoleId = r.Id AND g.AccessPermissionId = t.Id AND g.Scope = 2))
        THROW 51304, 'Role assignment verification failed.', 1;

    COMMIT TRANSACTION;

    SELECT p.[Key] AS PermissionKey, p.IsActive, p.SupportsScope,
        (SELECT COUNT(*) FROM dbo.AspNetRoles) AS TotalRoles,
        (SELECT COUNT(*) FROM dbo.AccessRolePermissions g WHERE g.AccessPermissionId = p.Id AND g.Scope = 2) AS GrantedRoles,
        (SELECT COUNT(*) FROM dbo.AccessUserPermissions g WHERE g.AccessPermissionId = p.Id AND g.IsAllowed = 0) AS PersonalDeniesPreserved
    FROM dbo.AccessPermissions p JOIN @Targets t ON t.Id = p.Id ORDER BY p.[Key];
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
