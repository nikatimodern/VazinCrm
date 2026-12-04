-- Run manually on SimuUserDb only. No CRM/Sepidar data is changed.
-- Preview first (@Apply=0); then set @Apply=1 and execute the whole file.
-- Existing ManageAccess remains the grant for changing catalog/role/user permissions.
-- ONLY newly created permissions inherit source assignments. Re-runs never restore revoked grants.
-- User overrides (including denies), scopes and selected/excluded members are copied unchanged.
-- Destination edit/sync permissions support record Scope even when the legacy ExportExternal source does not.
-- Existing targets are preserved and listed for review; they are never widened by this script.
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @Apply bit = 0;
-- These bootstrap copies predate assignment conditions. Use the current grant
-- editor for new grants after the conditions schema is installed.
IF @Apply = 1 AND (COL_LENGTH(N'dbo.AccessRolePermissions', N'ConditionSettings') IS NOT NULL
                OR COL_LENGTH(N'dbo.AccessUserPermissions', N'ConditionSettings') IS NOT NULL)
    THROW 51000, 'This bootstrap script must run before the assignment conditions migration.', 1;

IF DB_NAME()<>N'SimuUserDb' THROW 51320,'Select SimuUserDb before running this script.',1;
IF OBJECT_ID(N'dbo.AccessUserScopeMembers',N'U') IS NULL THROW 51321,'Access catalog schema is incomplete.',1;
DECLARE @Definitions TABLE(EntityKey nvarchar(128),SourceKey nvarchar(128),TargetKey nvarchar(128),Title nvarchar(256),SupportsScope bit,PRIMARY KEY(EntityKey,TargetKey));
INSERT INTO @Definitions VALUES
(N'ASetting',N'ManageAccess',N'ViewUsers',N'مشاهده کاربران',0),
(N'ASetting',N'ManageAccess',N'CreateUser',N'ایجاد کاربر',0),
(N'ASetting',N'ManageAccess',N'EditUser',N'ویرایش مشخصات کاربر',0),
(N'ASetting',N'ManageAccess',N'DeleteUser',N'حذف کاربر',0),
(N'ASetting',N'ManageAccess',N'ResetUserPassword',N'تغییر رمز کاربران توسط مدیر',0),
(N'ASetting',N'ManageAccess',N'ViewAccess',N'مشاهده تنظیمات سطح دسترسی',0),
(N'ASetting',N'ManageAccess',N'ManageRoles',N'ایجاد، تغییر نام و حذف نقش‌ها',0),
(N'ASetting',N'ManageAccess',N'RestoreAccessHistory',N'ایجاد نقطه بازگردانی و بازگرداندن تاریخچه دسترسی',0),
(N'PreFactor',N'ExportExternal',N'EditExternal',N'ویرایش سند در نرم‌افزار مقصد',1),
(N'PreFactor',N'ExportExternal',N'SynchronizeExternal',N'همگام‌سازی سند مقصد با ERP',1),
(N'Factor',N'ExportExternal',N'EditExternal',N'ویرایش سند در نرم‌افزار مقصد',1),
(N'Factor',N'ExportExternal',N'SynchronizeExternal',N'همگام‌سازی سند مقصد با ERP',1),
(N'SupplyFactor',N'ExportExternal',N'EditExternal',N'ویرایش سند در نرم‌افزار مقصد',1),
(N'SupplyFactor',N'ExportExternal',N'SynchronizeExternal',N'همگام‌سازی سند مقصد با ERP',1);
IF EXISTS(SELECT 1 FROM @Definitions d WHERE NOT EXISTS(
 SELECT 1 FROM dbo.AccessEntities e JOIN dbo.AccessPermissions p ON p.AccessEntityId=e.Id
 WHERE e.[Key]=d.EntityKey AND e.IsActive=1 AND p.[Key]=d.SourceKey AND p.IsActive=1))
 THROW 51322,'A source entity/permission is missing or inactive.',1;
IF EXISTS(SELECT 1 FROM @Definitions d JOIN dbo.AccessEntities e ON e.[Key]=d.EntityKey
 JOIN dbo.AccessPermissions p ON p.AccessEntityId=e.Id AND p.[Key]=d.TargetKey
 WHERE p.IsActive=0 OR p.SupportsScope<>d.SupportsScope)
 THROW 51323,'An existing target is inactive or has incompatible scope metadata. Review it first.',1;
SELECT d.*,p.Id AS ExistingTargetId,
 CASE WHEN p.Id IS NULL THEN N'Create and copy source assignments' ELSE N'Preserve existing target and all assignments' END AS PlannedAction
 FROM @Definitions d JOIN dbo.AccessEntities e ON e.[Key]=d.EntityKey
 LEFT JOIN dbo.AccessPermissions p ON p.AccessEntityId=e.Id AND p.[Key]=d.TargetKey;
IF @Apply=0 RETURN;
BEGIN TRY
 SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
 BEGIN TRANSACTION;
 DECLARE @New TABLE(Id uniqueidentifier PRIMARY KEY);
 INSERT INTO dbo.AccessPermissions(Id,AccessEntityId,[Key],Title,[Description],IsActive,SupportsScope,CreatedAtUtc)
 OUTPUT inserted.Id INTO @New
 SELECT NEWID(),e.Id,d.TargetKey,d.Title,d.Title,1,d.SupportsScope,SYSUTCDATETIME()
 FROM @Definitions d JOIN dbo.AccessEntities e ON e.[Key]=d.EntityKey AND e.IsActive=1
 WHERE NOT EXISTS(SELECT 1 FROM dbo.AccessPermissions p WITH(UPDLOCK,HOLDLOCK) WHERE p.AccessEntityId=e.Id AND p.[Key]=d.TargetKey);
 DECLARE @Copies TABLE(SourceId uniqueidentifier,TargetId uniqueidentifier PRIMARY KEY);
 INSERT INTO @Copies
 SELECT s.Id,t.Id FROM @Definitions d JOIN dbo.AccessEntities e ON e.[Key]=d.EntityKey
 JOIN dbo.AccessPermissions s ON s.AccessEntityId=e.Id AND s.[Key]=d.SourceKey
 JOIN dbo.AccessPermissions t ON t.AccessEntityId=e.Id AND t.[Key]=d.TargetKey
 JOIN @New n ON n.Id=t.Id;
 INSERT INTO dbo.AccessRolePermissions(RoleId,AccessPermissionId,Scope)
 SELECT g.RoleId,c.TargetId,g.Scope FROM @Copies c JOIN dbo.AccessRolePermissions g ON g.AccessPermissionId=c.SourceId;
 INSERT INTO dbo.AccessUserPermissions(UserId,AccessPermissionId,IsAllowed,Scope)
 SELECT g.UserId,c.TargetId,g.IsAllowed,g.Scope FROM @Copies c JOIN dbo.AccessUserPermissions g ON g.AccessPermissionId=c.SourceId;
 INSERT INTO dbo.AccessUserScopeMembers(UserId,AccessPermissionId,TargetUserId)
 SELECT m.UserId,c.TargetId,m.TargetUserId FROM @Copies c JOIN dbo.AccessUserScopeMembers m ON m.AccessPermissionId=c.SourceId;
 UPDATE p SET Title=N'تغییر مجوزهای نقش‌ها و کاربران',
 [Description]=N'تغییر مجوزها و محدوده نقش‌ها و کاربران، و تعریف یا ویرایش انتیتی‌ها و مجوزها؛ مدیریت خود نقش‌ها و بازگردانی تاریخچه مجوزهای مستقل دارند.'
 FROM dbo.AccessPermissions p JOIN dbo.AccessEntities e ON e.Id=p.AccessEntityId
 WHERE e.[Key]=N'ASetting' AND p.[Key]=N'ManageAccess';
 COMMIT TRANSACTION;
END TRY
BEGIN CATCH
 IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
 THROW;
END CATCH;
SELECT e.[Key] AS EntityKey,p.[Key] AS PermissionKey,p.Title,
 (SELECT COUNT(*) FROM dbo.AccessRolePermissions g WHERE g.AccessPermissionId=p.Id) AS RoleAssignments,
 (SELECT COUNT(*) FROM dbo.AccessUserPermissions g WHERE g.AccessPermissionId=p.Id) AS UserOverrides
 FROM @Definitions d JOIN dbo.AccessEntities e ON e.[Key]=d.EntityKey
 JOIN dbo.AccessPermissions p ON p.AccessEntityId=e.Id AND p.[Key]=d.TargetKey;
