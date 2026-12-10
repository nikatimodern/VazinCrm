-- UserConnection only. Preview with @Apply = 0. Verify the database name before applying.
-- Own/selected scopes are evaluated against the persisted pre-factor's creator.
-- Existing grants, overrides, and scope members retain their values.
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @ExpectedDatabase sysname = N'SimuUserDb';
DECLARE @Apply bit = 0;

IF DB_NAME() <> @ExpectedDatabase
    THROW 51280, 'Select the verified UserConnection database and set @ExpectedDatabase.', 1;

IF COL_LENGTH(N'dbo.AccessPermissions', N'SupportsScope') IS NULL OR
   OBJECT_ID(N'dbo.AccessUserScopeMembers', N'U') IS NULL
    THROW 51281, 'Apply the access catalog and selected-owner schema first.', 1;

DECLARE @PermissionId uniqueidentifier;
SELECT @PermissionId = p.Id
FROM dbo.AccessPermissions p
JOIN dbo.AccessEntities e ON e.Id = p.AccessEntityId
WHERE e.[Key] = N'OrderHead' AND p.[Key] = N'Create' AND e.IsActive = 1 AND p.IsActive = 1;

IF @PermissionId IS NULL
    THROW 51282, 'The active OrderHead.Create permission is missing.', 1;

IF @Apply = 1
BEGIN
    UPDATE dbo.AccessPermissions
    SET SupportsScope = 1
    WHERE Id = @PermissionId AND SupportsScope = 0;
END;

SELECT DB_NAME() AS DatabaseName, N'OrderHead.Create' AS PermissionKey, @Apply AS Applied,
       SupportsScope, CAST(1 AS bit) AS ExpectedSupportsScope,
       (SELECT COUNT(*) FROM dbo.AccessRolePermissions r WHERE r.AccessPermissionId = @PermissionId) AS ExistingRoleGrants,
       (SELECT COUNT(*) FROM dbo.AccessUserPermissions u WHERE u.AccessPermissionId = @PermissionId) AS ExistingUserOverrides
FROM dbo.AccessPermissions WHERE Id = @PermissionId;
