-- UserConnection only. Apply after AccLevel_AssignmentConditions.sql or its EF migration.
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Apply bit = 0;
DECLARE @Migration nvarchar(150) = N'20261204000200_AddPermissionRules';
DECLARE @Predecessor nvarchar(150) = N'20261204000100_AddAssignmentConditions';

IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NULL OR OBJECT_ID(N'dbo.AccessPermissions', N'U') IS NULL
    THROW 51000, 'Expected UserConnection access catalog schema was not found.', 1;

BEGIN TRANSACTION;
IF @Apply = 1
BEGIN
    DECLARE @LockResult int;
    EXEC @LockResult = sys.sp_getapplock @Resource = N'AccLevel.PermissionRulesMigration',
        @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 10000;
    IF @LockResult < 0
        THROW 51000, 'Could not lock this migration for deployment.', 1;
END;

IF NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId = @Predecessor) OR
   COL_LENGTH(N'dbo.AccessRolePermissions', N'ConditionSettings') <> 8000 OR
   COL_LENGTH(N'dbo.AccessUserPermissions', N'ConditionSettings') <> 8000 OR
   COL_LENGTH(N'dbo.AccessRolePermissions', N'ConditionSettings') IS NULL OR
   COL_LENGTH(N'dbo.AccessUserPermissions', N'ConditionSettings') IS NULL
    THROW 51000, 'Apply and verify the assignment-conditions migration first.', 1;

DECLARE @Applied bit = CASE WHEN EXISTS
    (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId = @Migration) THEN 1 ELSE 0 END;
DECLARE @HasColumn bit = CASE WHEN COL_LENGTH(N'dbo.AccessPermissions', N'RuleSettings') IS NULL THEN 0 ELSE 1 END;

IF @Applied <> @HasColumn OR EXISTS (
    SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.AccessPermissions') AND name = N'RuleSettings'
    AND (system_type_id <> TYPE_ID(N'nvarchar') OR max_length <> 8000 OR is_nullable <> 1))
    THROW 51000, 'Migration history and permission rule schema disagree.', 1;

IF @Apply = 1 AND @Applied = 0
BEGIN
    ALTER TABLE dbo.AccessPermissions ADD RuleSettings nvarchar(4000) NULL;
    INSERT INTO dbo.__EFMigrationsHistory (MigrationId, ProductVersion) VALUES (@Migration, N'10.0.14');
END;

COMMIT TRANSACTION;

SELECT DB_NAME() AS DatabaseName, @Migration AS MigrationId, @Apply AS ApplyRequested,
    CASE WHEN @Applied = 1 THEN N'Already installed' WHEN @Apply = 1 THEN N'Installed'
         ELSE N'Pending: adds nullable permission rules without changing grants' END AS [Status];
