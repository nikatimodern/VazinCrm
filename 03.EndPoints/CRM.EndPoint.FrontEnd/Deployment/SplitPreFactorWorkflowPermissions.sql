-- UserConnection only. Preview first. Apply only after the new shared card and its
-- modal hosts are deployed together; legacy role-shaped views still use retired keys.
-- Copy actual assignments, including conditions, explicit denies and selected/excluded owners.
-- Retain ChangeStatus inactive for historical audit. Never recopy after a successful split.
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @Apply bit = 0;

IF OBJECT_ID(N'dbo.AccessEntities', N'U') IS NULL OR
   OBJECT_ID(N'dbo.AccessPermissions', N'U') IS NULL OR
   OBJECT_ID(N'dbo.AccessRolePermissions', N'U') IS NULL OR
   OBJECT_ID(N'dbo.AccessUserPermissions', N'U') IS NULL OR
   OBJECT_ID(N'dbo.AccessUserScopeMembers', N'U') IS NULL OR
   COL_LENGTH(N'dbo.AccessRolePermissions', N'ConditionSettings') IS NULL OR
   COL_LENGTH(N'dbo.AccessUserPermissions', N'ConditionSettings') IS NULL OR
   COL_LENGTH(N'dbo.AccessPermissions', N'RuleSettings') IS NULL
    THROW 51190, 'Apply the UserConnection access catalog and permission-condition schema first.', 1;

DECLARE @EntityId uniqueidentifier = (SELECT Id FROM dbo.AccessEntities WHERE [Key] = N'PreFactor');
IF @EntityId IS NULL THROW 51191, 'PreFactor access catalog entity is missing.', 1;

DECLARE @Map TABLE(SourceKey nvarchar(64), TargetKey nvarchar(64) PRIMARY KEY,
    Title nvarchar(150), [Description] nvarchar(1000));
INSERT INTO @Map VALUES
(N'ApproveTamin', N'RejectTamin', N'عدم تأیید تأمین', N'عدم تأیید، لغو تأیید و لغو تأیید همراه با بازگشت تأمین'),
(N'ApproveSales', N'RejectSales', N'عدم تأیید مدیر فروش', N'عدم تأیید پیش‌فاکتور در مرحله مدیر فروش'),
(N'ApproveFinancial', N'RejectFinancial', N'عدم تأیید مالی', N'عدم تأیید، لغو تأیید و لغو تأیید همراه با بازگشت مالی'),
(N'EditSupply', N'EditSalesAmount', N'تعیین بهای فروش', N'ثبت و ویرایش بهای فروش اقلام پیش‌فاکتور'),
(N'ChangeStatus', N'Complete', N'اتمام کار پیش‌فاکتور', N'انتقال از مرحله تولید به تحویل'),
(N'ChangeStatus', N'UndoComplete', N'لغو اتمام کار پیش‌فاکتور', N'بازگشت از تحویل به تولید'),
(N'ChangeStatus', N'Close', N'بستن پیش‌فاکتور', N'انتقال پیش‌فاکتور به وضعیت بسته‌شده'),
(N'ChangeStatus', N'RestoreInvalid', N'بازگرداندن پیش‌فاکتور فاقد اعتبار', N'بازگرداندن پیش‌فاکتور فاقد اعتبار به گردش کار');

IF @Apply = 0
BEGIN
    SELECT DB_NAME() AS TargetDatabase, @EntityId AS EntityId;
    SELECT m.*, s.Id AS SourceId, s.IsActive AS SourceActive, t.Id AS TargetId,
        s.SupportsScope, s.GrantToAllAccounts, s.RuleSettings,
        (SELECT COUNT(*) FROM dbo.AccessRolePermissions g WHERE g.AccessPermissionId = s.Id) AS RoleGrants,
        (SELECT COUNT(*) FROM dbo.AccessUserPermissions g WHERE g.AccessPermissionId = s.Id) AS UserOverrides,
        (SELECT COUNT(*) FROM dbo.AccessUserScopeMembers g WHERE g.AccessPermissionId = s.Id) AS ScopeMembers
    FROM @Map m
    LEFT JOIN dbo.AccessPermissions s ON s.AccessEntityId = @EntityId AND s.[Key] = m.SourceKey
    LEFT JOIN dbo.AccessPermissions t ON t.AccessEntityId = @EntityId AND t.[Key] = m.TargetKey;
    SELECT e.[Key] AS EntityKey, p.[Key] AS PermissionKey, p.RuleSettings
    FROM dbo.AccessPermissions p JOIN dbo.AccessEntities e ON e.Id = p.AccessEntityId
    WHERE EXISTS (SELECT 1 FROM OPENJSON(CASE WHEN ISJSON(p.RuleSettings) = 1 THEN p.RuleSettings ELSE N'{}' END, '$.Dependencies')
        WITH (EntityKey nvarchar(64) '$.Target.Entity', ActionKey nvarchar(64) '$.Target.Action') d
        WHERE d.EntityKey = N'PreFactor' AND d.ActionKey = N'ChangeStatus');
    RETURN;
END;

BEGIN TRY
    BEGIN TRANSACTION;
    DECLARE @LockResult int;
    EXEC @LockResult = sys.sp_getapplock @Resource = N'AccLevel.PreFactorWorkflowSplit',
        @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 10000;
    IF @LockResult < 0 THROW 51192, 'Cannot lock workflow permission split.', 1;
    SELECT @EntityId = Id FROM dbo.AccessEntities WITH (UPDLOCK, HOLDLOCK) WHERE Id = @EntityId;
    DECLARE @OldId uniqueidentifier, @OldActive bit;
    SELECT @OldId = Id, @OldActive = IsActive FROM dbo.AccessPermissions WITH (UPDLOCK,HOLDLOCK)
        WHERE AccessEntityId = @EntityId AND [Key] = N'ChangeStatus';

    DECLARE @Existing int = (SELECT COUNT(*) FROM dbo.AccessPermissions p JOIN @Map m ON m.TargetKey = p.[Key] WHERE p.AccessEntityId = @EntityId);
    IF @Existing = (SELECT COUNT(*) FROM @Map) AND @OldActive = 0
    BEGIN
        COMMIT TRANSACTION;
        SELECT N'Already split. No grants were restored.' AS [Status];
        RETURN;
    END;
    IF @Existing <> 0 THROW 51193, 'Replacement permissions already exist. Review assignments before migration; no changes made.', 1;
    IF EXISTS (SELECT 1 FROM @Map m WHERE NOT EXISTS (SELECT 1 FROM dbo.AccessPermissions p
        WHERE p.AccessEntityId = @EntityId AND p.[Key] = m.SourceKey))
        THROW 51194, 'One or more source permissions are missing.', 1;

    -- The meaning of an existing dependency on ChangeStatus is ambiguous after the split.
    -- Stop rather than silently weaken or break a stored policy.
    IF EXISTS (SELECT 1 FROM dbo.AccessPermissions p WHERE p.RuleSettings IS NOT NULL AND ISJSON(p.RuleSettings) <> 1)
        THROW 51195, 'Invalid stored permission rules must be reviewed before splitting.', 1;
    IF EXISTS (SELECT 1 FROM dbo.AccessPermissions p CROSS APPLY
        OPENJSON(CASE WHEN ISJSON(p.RuleSettings) = 1 THEN p.RuleSettings ELSE N'{}' END, '$.Dependencies')
        WITH (EntityKey nvarchar(64) '$.Target.Entity', ActionKey nvarchar(64) '$.Target.Action') d
        WHERE d.EntityKey = N'PreFactor' AND d.ActionKey = N'ChangeStatus')
        THROW 51196, 'Stored dependencies refer to ChangeStatus. Resolve them before applying the split.', 1;

    INSERT INTO dbo.AccessPermissions (Id, AccessEntityId, [Key], Title, [Description], IsActive,
        SupportsScope, GrantToAllAccounts, RuleSettings, CreatedAtUtc)
    SELECT NEWID(), @EntityId, m.TargetKey, m.Title, m.[Description], s.IsActive,
        s.SupportsScope, s.GrantToAllAccounts, s.RuleSettings, SYSUTCDATETIME()
    FROM @Map m JOIN dbo.AccessPermissions s ON s.AccessEntityId = @EntityId AND s.[Key] = m.SourceKey;

    DECLARE @Copies TABLE(SourceId uniqueidentifier, TargetId uniqueidentifier PRIMARY KEY);
    INSERT INTO @Copies SELECT s.Id, t.Id FROM @Map m
        JOIN dbo.AccessPermissions s ON s.AccessEntityId = @EntityId AND s.[Key] = m.SourceKey
        JOIN dbo.AccessPermissions t ON t.AccessEntityId = @EntityId AND t.[Key] = m.TargetKey;

    INSERT INTO dbo.AccessRolePermissions (RoleId, AccessPermissionId, Scope, ConditionSettings)
    SELECT g.RoleId, c.TargetId, g.Scope, g.ConditionSettings FROM @Copies c
        JOIN dbo.AccessRolePermissions g ON g.AccessPermissionId = c.SourceId;

    INSERT INTO dbo.AccessUserPermissions (UserId, AccessPermissionId, IsAllowed, Scope, ConditionSettings)
    SELECT g.UserId, c.TargetId, g.IsAllowed, g.Scope, g.ConditionSettings FROM @Copies c
        JOIN dbo.AccessUserPermissions g ON g.AccessPermissionId = c.SourceId;

    INSERT INTO dbo.AccessUserScopeMembers (UserId, AccessPermissionId, TargetUserId)
    SELECT m.UserId, c.TargetId, m.TargetUserId FROM @Copies c
        JOIN dbo.AccessUserScopeMembers m ON m.AccessPermissionId = c.SourceId;

    UPDATE dbo.AccessPermissions SET IsActive = 0 WHERE Id = @OldId;
    UPDATE p SET [Description] = CASE p.[Key]
        WHEN N'ApproveTamin' THEN N'تأیید مرحله تأمین'
        WHEN N'ApproveSales' THEN N'تأیید مدیر فروش'
        WHEN N'ApproveFinancial' THEN N'تأیید مالی پیش‌فاکتور'
        WHEN N'EditSupply' THEN N'ویرایش اطلاعات بهای تأمین پیش‌فاکتور'
        ELSE p.[Description] END
    FROM dbo.AccessPermissions p WHERE p.AccessEntityId = @EntityId AND p.[Key] IN
        (N'ApproveTamin', N'ApproveSales', N'ApproveFinancial', N'EditSupply');

    COMMIT TRANSACTION;
    SELECT N'Split applied; original assignments retained for audit.' AS [Status];
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
