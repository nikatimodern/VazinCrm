-- UserConnection only. Apply after the permission-rules migration.
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Apply bit = 0;
DECLARE @Migration nvarchar(150) = N'20261205000100_RegisterPublishedReleaseNotesAccess';

IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NULL OR
   COL_LENGTH(N'dbo.AccessPermissions', N'RuleSettings') IS NULL
    THROW 51000, 'Expected UserConnection access catalog schema was not found.', 1;

BEGIN TRANSACTION;
IF @Apply = 1
BEGIN
    DECLARE @LockResult int;
    EXEC @LockResult = sys.sp_getapplock @Resource = N'AccLevel.PublishedReleaseNotesMigration',
        @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 10000;
    IF @LockResult < 0
        THROW 51000, 'Could not lock this migration for deployment.', 1;
END;

IF NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId = N'20261204000200_AddPermissionRules')
    THROW 51000, 'Apply and verify the permission-rules migration first.', 1;

DECLARE @Entity uniqueidentifier = (SELECT Id FROM dbo.AccessEntities WHERE [Key] = N'ReleaseNote');
IF @Entity IS NULL
    THROW 51000, 'Register ReleaseNote before its published-read permission.', 1;

DECLARE @Applied bit = CASE WHEN EXISTS
    (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId = @Migration) THEN 1 ELSE 0 END;
DECLARE @HasColumn bit = CASE WHEN COL_LENGTH(N'dbo.AccessPermissions', N'GrantToAllAccounts') IS NULL THEN 0 ELSE 1 END;
IF @Applied <> @HasColumn OR EXISTS (
    SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.AccessPermissions') AND name = N'GrantToAllAccounts'
    AND (system_type_id <> TYPE_ID(N'bit') OR is_nullable <> 0))
    THROW 51000, 'Migration history and the published-read schema disagree.', 1;

IF EXISTS (SELECT 1 FROM dbo.AccessPermissions WHERE AccessEntityId = @Entity AND [Key] = N'ReadPublished' AND SupportsScope = 1)
    THROW 51000, 'Existing ReleaseNote.ReadPublished has an incompatible Scope definition.', 1;

IF @Apply = 1 AND @Applied = 0
BEGIN
    ALTER TABLE dbo.AccessPermissions ADD GrantToAllAccounts bit NOT NULL DEFAULT (0);
    EXEC sys.sp_executesql N'
        IF NOT EXISTS (SELECT 1 FROM dbo.AccessPermissions WHERE AccessEntityId = @Entity AND [Key] = N''ReadPublished'')
            INSERT dbo.AccessPermissions (Id, AccessEntityId, [Key], Title, [Description], IsActive, SupportsScope, GrantToAllAccounts, CreatedAtUtc)
            VALUES (NEWID(), @Entity, N''ReadPublished'', N''مشاهده نسخه‌های منتشرشده'', N''مشاهده نسخه‌های منتشرشده در محدوده مخاطب انتشار'', 1, 0, 1, SYSUTCDATETIME());
        ELSE
            UPDATE dbo.AccessPermissions SET GrantToAllAccounts = 1
            WHERE AccessEntityId = @Entity AND [Key] = N''ReadPublished'';
    ', N'@Entity uniqueidentifier', @Entity;

    INSERT INTO dbo.__EFMigrationsHistory (MigrationId, ProductVersion) VALUES (@Migration, N'10.0.14');
END;

COMMIT TRANSACTION;

SELECT DB_NAME() AS DatabaseName, @Migration AS MigrationId, @Apply AS ApplyRequested,
    CASE WHEN @Applied = 1 THEN N'Already installed' WHEN @Apply = 1 THEN N'Installed'
         ELSE N'Pending: adds an independent published-read permission for authenticated accounts' END AS [Status];
