-- UserConnection only. Apply after the existing access-catalog migrations.
-- Leave @Apply = 0 for preview. Rollout requires an explicitly approved execution.
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Apply bit = 0;
DECLARE @Migration nvarchar(150) = N'20261204000100_AddAssignmentConditions';
DECLARE @Predecessor nvarchar(150) = N'20261125000400_RegisterRemainingAccessCatalog';

IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NULL OR
   OBJECT_ID(N'dbo.AccessRolePermissions', N'U') IS NULL OR
   OBJECT_ID(N'dbo.AccessUserPermissions', N'U') IS NULL
    THROW 51000, 'Expected UserConnection access catalog schema was not found.', 1;

BEGIN TRANSACTION;

IF @Apply = 1
BEGIN
    DECLARE @LockResult int;
    EXEC @LockResult = sys.sp_getapplock @Resource = N'AccLevel.AssignmentConditionsMigration',
        @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 10000;
    IF @LockResult < 0
        THROW 51000, 'Could not lock this migration for deployment.', 1;
END;

IF NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId = @Predecessor)
    THROW 51000, 'Apply and verify the preceding UserConnection migrations first.', 1;

DECLARE @Applied bit = CASE WHEN EXISTS
    (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId = @Migration) THEN 1 ELSE 0 END;
DECLARE @RoleColumn bit = CASE WHEN COL_LENGTH(N'dbo.AccessRolePermissions', N'ConditionSettings') IS NULL THEN 0 ELSE 1 END;
DECLARE @UserColumn bit = CASE WHEN COL_LENGTH(N'dbo.AccessUserPermissions', N'ConditionSettings') IS NULL THEN 0 ELSE 1 END;

IF (@Applied = 1 AND (@RoleColumn = 0 OR @UserColumn = 0)) OR
   (@Applied = 0 AND (@RoleColumn = 1 OR @UserColumn = 1)) OR
   EXISTS (SELECT 1 FROM sys.columns
           WHERE object_id IN (OBJECT_ID(N'dbo.AccessRolePermissions'), OBJECT_ID(N'dbo.AccessUserPermissions'))
             AND name = N'ConditionSettings'
             AND (system_type_id <> TYPE_ID(N'nvarchar') OR max_length <> 8000 OR is_nullable <> 1))
    THROW 51000, 'Migration history and assignment conditions schema disagree. Review this database before deployment.', 1;

IF @Apply = 1 AND @Applied = 0
BEGIN
    ALTER TABLE dbo.AccessRolePermissions ADD ConditionSettings nvarchar(4000) NULL;
    ALTER TABLE dbo.AccessUserPermissions ADD ConditionSettings nvarchar(4000) NULL;
    INSERT INTO dbo.__EFMigrationsHistory (MigrationId, ProductVersion) VALUES (@Migration, N'10.0.14');
END;

COMMIT TRANSACTION;

SELECT DB_NAME() AS DatabaseName, @Migration AS MigrationId, @Apply AS ApplyRequested,
    CASE WHEN @Applied = 1 THEN N'Already installed'
         WHEN @Apply = 1 THEN N'Installed'
         ELSE N'Pending: adds two nullable columns and preserves existing grants' END AS [Status];
