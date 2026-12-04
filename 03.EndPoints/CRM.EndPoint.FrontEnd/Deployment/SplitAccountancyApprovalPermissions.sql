-- Run manually in SimuUserDb (UserContextDb), not the CRM database.
-- Approval and rejection share each grant. Ownership remains Accountancy.UserCreatorID.
-- Copies the retired grant to all eight replacements, including user denies and selected/excluded owners.
-- Existing replacement grants/overrides are preserved. No role-name-based grants are introduced.
-- Deletes the retired permission and its assignments after copying active grants.
-- Run this AFTER the historical registration/complete-setup scripts.
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @Apply bit = 0;
-- These bootstrap copies predate assignment conditions. Use the current grant
-- editor for new grants after the conditions schema is installed.
IF @Apply = 1 AND (COL_LENGTH(N'dbo.AccessRolePermissions', N'ConditionSettings') IS NOT NULL
                OR COL_LENGTH(N'dbo.AccessUserPermissions', N'ConditionSettings') IS NOT NULL)
    THROW 51000, 'This bootstrap script must run before the assignment conditions migration.', 1;


IF OBJECT_ID(N'dbo.AccessEntities', N'U') IS NULL
   OR OBJECT_ID(N'dbo.AccessPermissions', N'U') IS NULL
   OR OBJECT_ID(N'dbo.AccessRolePermissions', N'U') IS NULL
   OR OBJECT_ID(N'dbo.AccessUserPermissions', N'U') IS NULL
   OR OBJECT_ID(N'dbo.AccessUserScopeMembers', N'U') IS NULL
   OR COL_LENGTH(N'dbo.AccessRolePermissions', N'Scope') IS NULL
   OR COL_LENGTH(N'dbo.AccessUserPermissions', N'Scope') IS NULL
    THROW 51120, 'The UserContextDb access catalog schema is required.', 1;

DECLARE @EntityId uniqueidentifier = (SELECT Id FROM dbo.AccessEntities WHERE [Key] = N'Accountancy');
IF @EntityId IS NULL THROW 51121, 'Register the Accountancy entity before running this script.', 1;

DECLARE @Permissions TABLE ([Key] nvarchar(128) PRIMARY KEY, Title nvarchar(256), Description nvarchar(1000));
INSERT INTO @Permissions ([Key], Title, Description) VALUES
(N'ApproveDepositCash', N'تأیید و رد واریزی نقدی', N'تأیید، رد و بازگشت از تأیید واریزی نقدی؛ مسئولیت مالی. اسکوپ بر اساس ثبت‌کننده صورتحساب است.'),
(N'ApproveDepositCheque', N'تأیید و رد واریزی چکی', N'تأیید، رد و بازگشت از تأیید واریزی چکی؛ مسئولیت مالی. اسکوپ بر اساس ثبت‌کننده صورتحساب است.'),
(N'ApproveDepositCredit', N'تأیید و رد واریزی اعتباری', N'تأیید، رد و بازگشت از تأیید واریزی اعتباری؛ مسئولیت تأمین. اسکوپ بر اساس ثبت‌کننده صورتحساب است.'),
(N'ApproveDepositBarter', N'تأیید و رد واریزی تهاتری', N'تأیید، رد و بازگشت از تأیید واریزی تهاتری؛ مسئولیت تأمین. اسکوپ بر اساس ثبت‌کننده صورتحساب است.'),
(N'ApproveReturnCash', N'تأیید و رد برگشتی نقدی', N'تأیید، رد و بازگشت از تأیید برگشتی نقدی؛ مسئولیت مالی. اسکوپ بر اساس ثبت‌کننده صورتحساب است.'),
(N'ApproveReturnCheque', N'تأیید و رد برگشتی چکی', N'تأیید، رد و بازگشت از تأیید برگشتی چکی؛ مسئولیت مالی. اسکوپ بر اساس ثبت‌کننده صورتحساب است.'),
(N'ApproveReturnCredit', N'تأیید و رد برگشتی اعتباری', N'تأیید، رد و بازگشت از تأیید برگشتی اعتباری؛ مسئولیت تأمین. اسکوپ بر اساس ثبت‌کننده صورتحساب است.'),
(N'ApproveReturnBarter', N'تأیید و رد برگشتی تهاتری', N'تأیید، رد و بازگشت از تأیید برگشتی تهاتری؛ مسئولیت تأمین. اسکوپ بر اساس ثبت‌کننده صورتحساب است.');

DECLARE @OldPermissionId uniqueidentifier =
    (SELECT Id FROM dbo.AccessPermissions WHERE AccessEntityId = @EntityId AND [Key] = N'Approve');

IF @Apply = 0
BEGIN
    SELECT DB_NAME() AS TargetDatabase, @EntityId AS AccountancyEntityId, N'صورتحساب' AS NewEntityTitle;
    SELECT p.*, existing.Id AS ExistingPermissionId, existing.IsActive
    FROM @Permissions p
    LEFT JOIN dbo.AccessPermissions existing ON existing.AccessEntityId = @EntityId AND existing.[Key] = p.[Key];
    SELECT
        (SELECT COUNT(*) FROM dbo.AccessRolePermissions WHERE AccessPermissionId = @OldPermissionId) AS SourceRoleGrants,
        (SELECT COUNT(*) FROM dbo.AccessUserPermissions WHERE AccessPermissionId = @OldPermissionId) AS SourceUserOverrides,
        (SELECT COUNT(*) FROM dbo.AccessUserScopeMembers WHERE AccessPermissionId = @OldPermissionId) AS SourceScopeMembers;
    RETURN;
END;

BEGIN TRY
    BEGIN TRANSACTION;

    -- Lock the entity to serialize repeat executions and protect the insert-if-missing steps.
    SELECT @EntityId = Id FROM dbo.AccessEntities WITH (UPDLOCK, HOLDLOCK) WHERE Id = @EntityId;
    UPDATE dbo.AccessEntities
    SET Title = N'صورتحساب', Description = N'صورتحساب‌های واریزی، برگشتی و بدهکاری'
    WHERE Id = @EntityId;

    INSERT INTO dbo.AccessPermissions (Id, AccessEntityId, [Key], Title, Description, IsActive, SupportsScope, CreatedAtUtc)
    SELECT NEWID(), @EntityId, p.[Key], p.Title, p.Description, 1, 1, SYSUTCDATETIME()
    FROM @Permissions p
    WHERE NOT EXISTS (SELECT 1 FROM dbo.AccessPermissions existing
                      WHERE existing.AccessEntityId = @EntityId AND existing.[Key] = p.[Key]);

    -- Refresh descriptions without undoing an administrator's later activation/deactivation choices.
    UPDATE target SET Title = p.Title, Description = p.Description, SupportsScope = 1
    FROM dbo.AccessPermissions target
    JOIN @Permissions p ON p.[Key] = target.[Key]
    WHERE target.AccessEntityId = @EntityId;

    DECLARE @Targets TABLE (Id uniqueidentifier PRIMARY KEY);
    INSERT INTO @Targets
    SELECT target.Id FROM dbo.AccessPermissions target
    JOIN @Permissions p ON p.[Key] = target.[Key]
    WHERE target.AccessEntityId = @EntityId;

    -- Only migrate an active source once. Reruns must not restore grants revoked after migration.
    IF EXISTS (SELECT 1 FROM dbo.AccessPermissions WHERE Id = @OldPermissionId AND IsActive = 1)
    BEGIN
        INSERT INTO dbo.AccessRolePermissions (RoleId, AccessPermissionId, Scope)
        SELECT source.RoleId, target.Id, source.Scope
        FROM dbo.AccessRolePermissions source CROSS JOIN @Targets target
        WHERE source.AccessPermissionId = @OldPermissionId
          AND NOT EXISTS (SELECT 1 FROM dbo.AccessRolePermissions existing
                          WHERE existing.RoleId = source.RoleId AND existing.AccessPermissionId = target.Id);

        DECLARE @CopiedOverrides TABLE (UserId nvarchar(450), AccessPermissionId uniqueidentifier,
                                       PRIMARY KEY (UserId, AccessPermissionId));
        INSERT INTO dbo.AccessUserPermissions (UserId, AccessPermissionId, IsAllowed, Scope)
        OUTPUT inserted.UserId, inserted.AccessPermissionId INTO @CopiedOverrides
        SELECT source.UserId, target.Id, source.IsAllowed, source.Scope
        FROM dbo.AccessUserPermissions source CROSS JOIN @Targets target
        WHERE source.AccessPermissionId = @OldPermissionId
          AND NOT EXISTS (SELECT 1 FROM dbo.AccessUserPermissions existing
                          WHERE existing.UserId = source.UserId AND existing.AccessPermissionId = target.Id);

        INSERT INTO dbo.AccessUserScopeMembers (UserId, AccessPermissionId, TargetUserId)
        SELECT member.UserId, copied.AccessPermissionId, member.TargetUserId
        FROM dbo.AccessUserScopeMembers member
        JOIN @CopiedOverrides copied ON copied.UserId = member.UserId
        WHERE member.AccessPermissionId = @OldPermissionId;

    END;

    -- Also removes the inactive source left by the previous version of this script.
    -- Replacement assignments are never deleted or recopied from an inactive source.
    DELETE FROM dbo.AccessUserScopeMembers WHERE AccessPermissionId = @OldPermissionId;
    DELETE FROM dbo.AccessUserPermissions WHERE AccessPermissionId = @OldPermissionId;
    DELETE FROM dbo.AccessRolePermissions WHERE AccessPermissionId = @OldPermissionId;
    DELETE FROM dbo.AccessPermissions WHERE Id = @OldPermissionId AND AccessEntityId = @EntityId AND [Key] = N'Approve';

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;

SELECT entity.Title AS EntityTitle, permission.[Key], permission.Title, permission.IsActive, permission.SupportsScope,
       (SELECT COUNT(*) FROM dbo.AccessRolePermissions WHERE AccessPermissionId = permission.Id) AS RoleGrants,
       (SELECT COUNT(*) FROM dbo.AccessUserPermissions WHERE AccessPermissionId = permission.Id) AS UserOverrides,
       (SELECT COUNT(*) FROM dbo.AccessUserScopeMembers WHERE AccessPermissionId = permission.Id) AS ScopeMembers
FROM dbo.AccessPermissions permission
JOIN dbo.AccessEntities entity ON entity.Id = permission.AccessEntityId
WHERE entity.Id = @EntityId AND permission.[Key] IN (SELECT [Key] FROM @Permissions)
ORDER BY permission.[Key];

SELECT COUNT(*) AS RemainingLegacyPermissions FROM dbo.AccessPermissions
WHERE AccessEntityId = @EntityId AND [Key] = N'Approve';

-- Restart/reload open CRM pages after applying; manual SQL does not publish an AccessLive notification.
