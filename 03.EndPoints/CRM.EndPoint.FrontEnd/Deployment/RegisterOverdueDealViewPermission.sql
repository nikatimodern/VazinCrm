-- Run manually in SimuUserDb / UserContextDb, never the CRM database.
-- Adds a separate view grant for the overdue open-orders page.
-- On first creation only, copies Deal.View assignments to preserve current access.
-- Run the initial copy before assignment conditions and stored permission rules are installed.
-- Existing ViewOverdue assignments are never overwritten or restored on rerun.
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @EntityId uniqueidentifier = (SELECT Id FROM dbo.AccessEntities WHERE [Key] = N'Deal');
DECLARE @SourceId uniqueidentifier =
    (SELECT Id FROM dbo.AccessPermissions WHERE AccessEntityId = @EntityId AND [Key] = N'View');
IF @EntityId IS NULL OR @SourceId IS NULL
    THROW 51130, 'Register Deal and Deal.View in UserContextDb first.', 1;
IF OBJECT_ID(N'dbo.AccessUserScopeMembers', N'U') IS NULL
    THROW 51131, 'The UserContextDb selected-owner scope schema is required.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    SELECT @EntityId = Id FROM dbo.AccessEntities WITH (UPDLOCK, HOLDLOCK) WHERE Id = @EntityId;
    DECLARE @PermissionId uniqueidentifier =
        (SELECT Id FROM dbo.AccessPermissions WHERE AccessEntityId = @EntityId AND [Key] = N'ViewOverdue');

    IF @PermissionId IS NULL
    BEGIN
        IF COL_LENGTH(N'dbo.AccessRolePermissions', N'ConditionSettings') IS NOT NULL OR
           COL_LENGTH(N'dbo.AccessUserPermissions', N'ConditionSettings') IS NOT NULL OR
           COL_LENGTH(N'dbo.AccessPermissions', N'RuleSettings') IS NOT NULL
            THROW 51132, 'The initial overdue grant copy requires a reviewed condition-aware plan on this database.', 1;

        SET @PermissionId = NEWID();
        INSERT INTO dbo.AccessPermissions
            (Id, AccessEntityId, [Key], Title, Description, IsActive, SupportsScope, CreatedAtUtc)
        VALUES (@PermissionId, @EntityId, N'ViewOverdue', N'مشاهده سفارشات باز معوقه',
            N'مشاهده صفحه، منو، شمارنده و جزئیات سفارشات باز معوقه؛ اسکوپ بر اساس ثبت‌کننده سفارش است. مشاهده به‌تنهایی اجازه ثبت پیگیری نمی‌دهد. دسترسی این صفحه مستقل از مجوز مشاهده عمومی سفارشات است.',
            1, 1, SYSUTCDATETIME());

        IF EXISTS (SELECT 1 FROM dbo.AccessPermissions WHERE Id = @SourceId AND IsActive = 1)
        BEGIN
            INSERT INTO dbo.AccessRolePermissions (RoleId, AccessPermissionId, Scope)
            SELECT RoleId, @PermissionId, Scope FROM dbo.AccessRolePermissions WHERE AccessPermissionId = @SourceId;

            INSERT INTO dbo.AccessUserPermissions (UserId, AccessPermissionId, IsAllowed, Scope)
            SELECT UserId, @PermissionId, IsAllowed, Scope FROM dbo.AccessUserPermissions WHERE AccessPermissionId = @SourceId;

            INSERT INTO dbo.AccessUserScopeMembers (UserId, AccessPermissionId, TargetUserId)
            SELECT UserId, @PermissionId, TargetUserId FROM dbo.AccessUserScopeMembers WHERE AccessPermissionId = @SourceId;
        END;
    END;

    UPDATE dbo.AccessPermissions
    SET Title = N'مشاهده سفارشات باز معوقه', SupportsScope = 1,
        Description = N'مشاهده صفحه، منو، شمارنده و جزئیات سفارشات باز معوقه؛ اسکوپ بر اساس ثبت‌کننده سفارش است. مشاهده به‌تنهایی اجازه ثبت پیگیری نمی‌دهد. دسترسی این صفحه مستقل از مجوز مشاهده عمومی سفارشات است.'
    WHERE Id = @PermissionId;

    UPDATE dbo.AccessPermissions
    SET Description = N'ثبت و ویرایش یادداشت و تاریخ پیگیری سفارشات باز معوقه؛ علاوه بر این مجوز، مشاهده همان سفارش در Deal.ViewOverdue لازم است. تغییر وضعیت سفارش نیز به Deal.ChangeStatus نیاز دارد.'
    WHERE AccessEntityId = @EntityId AND [Key] = N'ManageFollowUp';

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;

SELECT [Key], Title, Description, IsActive, SupportsScope
FROM dbo.AccessPermissions
WHERE AccessEntityId = @EntityId AND [Key] IN (N'ViewOverdue', N'ManageFollowUp');
-- Reload open pages after applying; manual SQL does not publish AccessLive notifications.
