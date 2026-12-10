-- UserConnection only. Review @Apply = 0 before applying the 36 independent keys.
-- @CopyExistingGrants controls the initial transfer from legacy View/Create/Delete.
-- Existing typed keys and grants are preserved. No new condition or rule is authored here.
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @ExpectedDatabase sysname = N'SimuUserDb';
DECLARE @Apply bit = 0;
DECLARE @CopyExistingGrants bit = 1;

IF DB_NAME() <> @ExpectedDatabase
    THROW 51290, 'Select the verified UserConnection database and set @ExpectedDatabase.', 1;

IF COL_LENGTH(N'dbo.AccessPermissions', N'RuleSettings') IS NULL OR
   COL_LENGTH(N'dbo.AccessPermissions', N'GrantToAllAccounts') IS NULL OR
   COL_LENGTH(N'dbo.AccessRolePermissions', N'ConditionSettings') IS NULL OR
   COL_LENGTH(N'dbo.AccessUserPermissions', N'ConditionSettings') IS NULL OR
   OBJECT_ID(N'dbo.AccessUserScopeMembers', N'U') IS NULL
    THROW 51291, 'Apply the current access catalog schema first.', 1;

DECLARE @Entity uniqueidentifier = (SELECT Id FROM dbo.AccessEntities WHERE [Key] = N'Attachment' AND IsActive = 1);
IF @Entity IS NULL THROW 51292, 'Register and activate the Attachment catalog entity first.', 1;

DECLARE @Permissions TABLE (ActionKey nvarchar(10), PermissionKey nvarchar(64) PRIMARY KEY, Title nvarchar(150));
INSERT @Permissions (ActionKey, PermissionKey, Title)
SELECT operations.ActionKey, operations.ActionKey + N'_' + types.TypeKey, operations.TitlePrefix + N' ' + types.Title
FROM (VALUES (N'View',N'مشاهده'),(N'Create',N'ثبت'),(N'Delete',N'حذف')) operations(ActionKey, TitlePrefix)
CROSS JOIN (VALUES
    (N'DocPayFactor',N'پیوست پرداخت فاکتور'),
    (N'AcceptedCusPreFactor',N'پیوست تأیید دستی پیش‌فاکتور'),
    (N'ContractAttach',N'پیوست قرارداد'),
    (N'DocPayPreFactor',N'پیوست پرداخت پیش‌فاکتور'),
    (N'UploadCustomerPf',N'پیوست واریزی پیش‌فاکتور مشتری'),
    (N'UploadSalesExpertPf',N'پیوست واریزی پیش‌فاکتور کارشناس فروش'),
    (N'Chat',N'پیوست پیام'),
    (N'SupplyFactor',N'پیوست فاکتور تأمین'),
    (N'Payment',N'پیوست پرداخت به تأمین‌کننده'),
    (N'Cash',N'پیوست تنخواه'),
    (N'requestAmount',N'پیوست درخواست وجه'),
    (N'transfer',N'پیوست نقل‌وانتقال')
) types(TypeKey, Title);

IF @Apply = 1
BEGIN TRY
    BEGIN TRANSACTION;
    SELECT @Entity = Id FROM dbo.AccessEntities WITH (UPDLOCK, HOLDLOCK)
    WHERE Id = @Entity AND IsActive = 1;
    IF @@ROWCOUNT <> 1 THROW 51292, 'Attachment catalog entity is inactive or missing.', 1;

    IF EXISTS (SELECT 1 FROM dbo.AccessPermissions p JOIN @Permissions m ON m.PermissionKey = p.[Key]
        WHERE p.AccessEntityId = @Entity AND (p.SupportsScope = 0 OR p.GrantToAllAccounts = 1))
        THROW 51293, 'An existing typed permission has incompatible scope or universal grants.', 1;

    DECLARE @New TABLE (ActionKey nvarchar(10), PermissionKey nvarchar(64), Title nvarchar(150), TargetId uniqueidentifier PRIMARY KEY);
    INSERT @New SELECT m.ActionKey, m.PermissionKey, m.Title, NEWID()
    FROM @Permissions m
    WHERE NOT EXISTS (SELECT 1 FROM dbo.AccessPermissions p WHERE p.AccessEntityId = @Entity AND p.[Key] = m.PermissionKey);

    IF @CopyExistingGrants = 1 AND EXISTS (
        SELECT 1 FROM @New n JOIN dbo.AccessPermissions s ON s.[Key] = n.ActionKey AND s.AccessEntityId = @Entity
        WHERE s.IsActive = 1 AND (s.RuleSettings IS NOT NULL OR s.GrantToAllAccounts = 1 OR s.SupportsScope = 0))
        THROW 51294, 'Review legacy rules or unscoped/universal grants before transfer. Use explicit typed assignments if needed.', 1;

    INSERT dbo.AccessPermissions (Id, AccessEntityId, [Key], Title, [Description], IsActive, SupportsScope, GrantToAllAccounts, CreatedAtUtc)
    SELECT n.TargetId, @Entity, n.PermissionKey, n.Title, n.Title, 1, 1, 0, SYSUTCDATETIME() FROM @New n;

    IF @CopyExistingGrants = 1
    BEGIN
        DECLARE @Copies TABLE (SourceId uniqueidentifier, TargetId uniqueidentifier PRIMARY KEY);
        INSERT @Copies SELECT s.Id, n.TargetId FROM @New n
        JOIN dbo.AccessPermissions s ON s.AccessEntityId = @Entity AND s.[Key] = n.ActionKey AND s.IsActive = 1;

        INSERT dbo.AccessRolePermissions (RoleId, AccessPermissionId, Scope, ConditionSettings)
        SELECT g.RoleId, c.TargetId, g.Scope, g.ConditionSettings
        FROM @Copies c JOIN dbo.AccessRolePermissions g ON g.AccessPermissionId = c.SourceId;

        INSERT dbo.AccessUserPermissions (UserId, AccessPermissionId, IsAllowed, Scope, ConditionSettings)
        SELECT g.UserId, c.TargetId, g.IsAllowed, g.Scope, g.ConditionSettings
        FROM @Copies c JOIN dbo.AccessUserPermissions g ON g.AccessPermissionId = c.SourceId;

        INSERT dbo.AccessUserScopeMembers (UserId, AccessPermissionId, TargetUserId)
        SELECT m.UserId, c.TargetId, m.TargetUserId
        FROM @Copies c JOIN dbo.AccessUserScopeMembers m ON m.AccessPermissionId = c.SourceId;
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;

SELECT DB_NAME() AS DatabaseName, @Apply AS Applied, @CopyExistingGrants AS CopyExistingGrants;
SELECT m.PermissionKey, m.Title, t.IsActive, t.SupportsScope,
       s.[Key] AS LegacySource, s.IsActive AS LegacySourceActive, s.SupportsScope AS LegacySupportsScope,
       CAST(CASE WHEN s.RuleSettings IS NULL THEN 0 ELSE 1 END AS bit) AS LegacyHasStoredRules,
       s.GrantToAllAccounts AS LegacyUniversalGrant,
       (SELECT COUNT(*) FROM dbo.AccessRolePermissions g WHERE g.AccessPermissionId = s.Id) AS LegacyRoleGrants,
       (SELECT COUNT(*) FROM dbo.AccessUserPermissions g WHERE g.AccessPermissionId = s.Id AND g.IsAllowed = 1) AS LegacyAllows,
       (SELECT COUNT(*) FROM dbo.AccessUserPermissions g WHERE g.AccessPermissionId = s.Id AND g.IsAllowed = 0) AS LegacyDenies
FROM @Permissions m
LEFT JOIN dbo.AccessPermissions t ON t.AccessEntityId = @Entity AND t.[Key] = m.PermissionKey
LEFT JOIN dbo.AccessPermissions s ON s.AccessEntityId = @Entity AND s.[Key] = m.ActionKey
ORDER BY m.PermissionKey;
