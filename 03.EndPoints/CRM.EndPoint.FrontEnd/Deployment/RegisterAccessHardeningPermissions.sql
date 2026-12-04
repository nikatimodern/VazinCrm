-- Access hardening handoff. Run only against SimuUserDb (UserContextDb/UserConnection).
-- 1. Execute unchanged (@Apply=0) and review the proposed additions/copies.
-- 2. Set @Apply=1 and execute this entire file. Re-execution does not overwrite grants or overrides.
-- No Taxation module or Customer.RebuildDerivedData permission is registered.
-- Initial ASetting.ChangeUserStatus, Product.ExportExternal and LogSystem.ViewUserEvents grants are Admin-only.
-- Delegated product exporters must be granted Product.ExportExternal explicitly after review.
-- DeleteExternal starts with the corresponding ExportExternal grants/overrides, including denies and scope members.
-- CashGroup.Delete starts with Approve grants only where no explicit target grant/override exists.
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @Apply bit = 0;
-- These bootstrap copies predate assignment conditions. Use the current grant
-- editor for new grants after the conditions schema is installed.
IF @Apply = 1 AND (COL_LENGTH(N'dbo.AccessRolePermissions', N'ConditionSettings') IS NOT NULL
                OR COL_LENGTH(N'dbo.AccessUserPermissions', N'ConditionSettings') IS NOT NULL)
    THROW 51000, 'This bootstrap script must run before the assignment conditions migration.', 1;

IF DB_NAME()<>N'SimuUserDb' THROW 51260,'Select SimuUserDb before running this script.',1;
IF OBJECT_ID(N'dbo.AccessUserScopeMembers',N'U') IS NULL THROW 51261,'Access catalog schema is incomplete.',1;
DECLARE @Permissions TABLE(EntityKey nvarchar(128),PermissionKey nvarchar(128),Title nvarchar(256),SupportsScope bit,PRIMARY KEY(EntityKey,PermissionKey));
INSERT INTO @Permissions VALUES
(N'ASetting',N'ChangeUserStatus',N'قفل و بازکردن حساب کاربران',0),
(N'LogSystem',N'ViewUserEvents',N'مشاهده رویدادهای ورود و خروج کاربران',0),
(N'Factor',N'DeleteExternal',N'حذف فاکتور از نرم‌افزار مقصد',1),
(N'PreFactor',N'DeleteExternal',N'حذف پیش‌فاکتور از نرم‌افزار مقصد',1),
(N'SupplyFactor',N'DeleteExternal',N'حذف فاکتور خرید یا رسید از نرم‌افزار مقصد',1),
(N'Product',N'ExportExternal',N'ثبت کالا در نرم‌افزار مقصد',0),
(N'Carizo',N'Assign',N'واگذاری فعالیت و مشاهده افراد واگذارشده',1),
(N'CashGroup',N'Delete',N'حذف گروه هنگام ردکردن؛ نیازمند مجوز تایید گروه نیز هست',1);
DECLARE @Grants TABLE(RoleName nvarchar(256),EntityKey nvarchar(128),PermissionKey nvarchar(128),Scope tinyint);
INSERT INTO @Grants VALUES
(N'مدیر ارشد',N'ASetting',N'ChangeUserStatus',2),
(N'مدیر ارشد',N'LogSystem',N'ViewUserEvents',2),
(N'مدیر ارشد',N'Product',N'ExportExternal',2),
(N'مدیر ارشد',N'Carizo',N'Assign',1),
(N'مدیر فروش',N'Carizo',N'Assign',1),
(N'مدیر تامین',N'Carizo',N'Assign',1),
(N'مدیر مالی',N'Carizo',N'Assign',1),
(N'مدیر عامل',N'Carizo',N'Assign',1);
IF EXISTS(SELECT 1 FROM @Permissions v WHERE NOT EXISTS(SELECT 1 FROM dbo.AccessEntities e WHERE e.[Key]=v.EntityKey AND e.IsActive=1))
 THROW 51262,'Required entity is missing or inactive. No changes were applied.',1;
IF EXISTS(SELECT 1 FROM @Permissions v JOIN dbo.AccessEntities e ON e.[Key]=v.EntityKey JOIN dbo.AccessPermissions p ON p.AccessEntityId=e.Id AND p.[Key]=v.PermissionKey WHERE p.IsActive=0 OR p.SupportsScope<>v.SupportsScope)
 THROW 51263,'Existing permission is disabled or has incompatible scope metadata. Review it first.',1;
SELECT v.*,p.Id AS ExistingPermissionId FROM @Permissions v JOIN dbo.AccessEntities e ON e.[Key]=v.EntityKey
 LEFT JOIN dbo.AccessPermissions p ON p.AccessEntityId=e.Id AND p.[Key]=v.PermissionKey;
SELECT v.*,r.Id AS RoleId,g.Scope AS ExistingScope FROM @Grants v LEFT JOIN dbo.AspNetRoles r ON r.Name=v.RoleName
 JOIN dbo.AccessEntities e ON e.[Key]=v.EntityKey LEFT JOIN dbo.AccessPermissions p ON p.AccessEntityId=e.Id AND p.[Key]=v.PermissionKey
 LEFT JOIN dbo.AccessRolePermissions g ON g.RoleId=r.Id AND g.AccessPermissionId=p.Id;
SELECT e.[Key] AS EntityKey,m.SourceKey,m.TargetKey,
 (SELECT COUNT(*) FROM dbo.AccessRolePermissions g WHERE g.AccessPermissionId=s.Id AND NOT EXISTS(SELECT 1 FROM dbo.AccessRolePermissions x WHERE x.RoleId=g.RoleId AND x.AccessPermissionId=t.Id)) AS NewRoleCopies,
 (SELECT COUNT(*) FROM dbo.AccessUserPermissions g WHERE g.AccessPermissionId=s.Id AND NOT EXISTS(SELECT 1 FROM dbo.AccessUserPermissions x WHERE x.UserId=g.UserId AND x.AccessPermissionId=t.Id)) AS NewUserOverrideCopies
 FROM (VALUES (N'Factor',N'ExportExternal',N'DeleteExternal'),(N'PreFactor',N'ExportExternal',N'DeleteExternal'),(N'SupplyFactor',N'ExportExternal',N'DeleteExternal'),(N'CashGroup',N'Approve',N'Delete')) m(EntityKey,SourceKey,TargetKey)
 JOIN dbo.AccessEntities e ON e.[Key]=m.EntityKey
 JOIN dbo.AccessPermissions s ON s.AccessEntityId=e.Id AND s.[Key]=m.SourceKey
 LEFT JOIN dbo.AccessPermissions t ON t.AccessEntityId=e.Id AND t.[Key]=m.TargetKey;
IF @Apply=0 RETURN;
BEGIN TRY
 BEGIN TRANSACTION;
 INSERT INTO dbo.AccessPermissions(Id,AccessEntityId,[Key],Title,[Description],IsActive,SupportsScope,CreatedAtUtc)
 SELECT NEWID(),e.Id,v.PermissionKey,v.Title,v.Title,1,v.SupportsScope,SYSUTCDATETIME()
 FROM @Permissions v JOIN dbo.AccessEntities e ON e.[Key]=v.EntityKey AND e.IsActive=1
 WHERE NOT EXISTS(SELECT 1 FROM dbo.AccessPermissions p WITH(UPDLOCK,HOLDLOCK) WHERE p.AccessEntityId=e.Id AND p.[Key]=v.PermissionKey);
 INSERT INTO dbo.AccessRolePermissions(RoleId,AccessPermissionId,Scope)
 SELECT r.Id,p.Id,v.Scope FROM @Grants v JOIN dbo.AspNetRoles r ON r.Name=v.RoleName
 JOIN dbo.AccessEntities e ON e.[Key]=v.EntityKey AND e.IsActive=1
 JOIN dbo.AccessPermissions p ON p.AccessEntityId=e.Id AND p.[Key]=v.PermissionKey AND p.IsActive=1
 WHERE NOT EXISTS(SELECT 1 FROM dbo.AccessRolePermissions g WITH(UPDLOCK,HOLDLOCK) WHERE g.RoleId=r.Id AND g.AccessPermissionId=p.Id);

 -- Preserve existing target overrides; copy scope members only for newly inserted overrides.
 DECLARE @HardeningCopies TABLE(SourceId uniqueidentifier,TargetId uniqueidentifier);
 INSERT INTO @HardeningCopies
 SELECT s.Id,t.Id FROM (VALUES (N'Factor',N'ExportExternal',N'DeleteExternal'),(N'PreFactor',N'ExportExternal',N'DeleteExternal'),(N'SupplyFactor',N'ExportExternal',N'DeleteExternal'),(N'CashGroup',N'Approve',N'Delete')) m(EntityKey,SourceKey,TargetKey)
 JOIN dbo.AccessEntities e ON e.[Key]=m.EntityKey AND e.IsActive=1
 JOIN dbo.AccessPermissions s ON s.AccessEntityId=e.Id AND s.[Key]=m.SourceKey AND s.IsActive=1
 JOIN dbo.AccessPermissions t ON t.AccessEntityId=e.Id AND t.[Key]=m.TargetKey AND t.IsActive=1;
 INSERT INTO dbo.AccessRolePermissions(RoleId,AccessPermissionId,Scope)
 SELECT g.RoleId,c.TargetId,g.Scope FROM @HardeningCopies c JOIN dbo.AccessRolePermissions g ON g.AccessPermissionId=c.SourceId
 WHERE NOT EXISTS(SELECT 1 FROM dbo.AccessRolePermissions t WITH(UPDLOCK,HOLDLOCK) WHERE t.RoleId=g.RoleId AND t.AccessPermissionId=c.TargetId);
 DECLARE @HardeningUsers TABLE(UserId nvarchar(450),PermissionId uniqueidentifier);
 INSERT INTO dbo.AccessUserPermissions(UserId,AccessPermissionId,IsAllowed,Scope)
 OUTPUT inserted.UserId,inserted.AccessPermissionId INTO @HardeningUsers
 SELECT g.UserId,c.TargetId,g.IsAllowed,g.Scope FROM @HardeningCopies c JOIN dbo.AccessUserPermissions g ON g.AccessPermissionId=c.SourceId
 WHERE NOT EXISTS(SELECT 1 FROM dbo.AccessUserPermissions t WITH(UPDLOCK,HOLDLOCK) WHERE t.UserId=g.UserId AND t.AccessPermissionId=c.TargetId);
 INSERT INTO dbo.AccessUserScopeMembers(UserId,AccessPermissionId,TargetUserId)
 SELECT u.UserId,c.TargetId,m.TargetUserId FROM @HardeningUsers u JOIN @HardeningCopies c ON c.TargetId=u.PermissionId
 JOIN dbo.AccessUserScopeMembers m ON m.UserId=u.UserId AND m.AccessPermissionId=c.SourceId
 WHERE NOT EXISTS(SELECT 1 FROM dbo.AccessUserScopeMembers t WITH(UPDLOCK,HOLDLOCK) WHERE t.UserId=u.UserId AND t.AccessPermissionId=c.TargetId AND t.TargetUserId=m.TargetUserId);
 UPDATE p SET Title=N'حذف گروه هنگام ردکردن', [Description]=N'Rejecting a group deletes the group and returns its items to their owners. Requires CashGroup.Approve and CashGroup.Delete plus approval access to every cash item.'
 FROM dbo.AccessPermissions p JOIN dbo.AccessEntities e ON e.Id=p.AccessEntityId WHERE e.[Key]=N'CashGroup' AND p.[Key]=N'Delete';
 COMMIT TRANSACTION;
END TRY
BEGIN CATCH
 IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
 THROW;
END CATCH;
SELECT e.[Key] AS EntityKey,p.[Key] AS PermissionKey,p.Title,p.SupportsScope,p.IsActive
 FROM @Permissions v JOIN dbo.AccessEntities e ON e.[Key]=v.EntityKey JOIN dbo.AccessPermissions p ON p.AccessEntityId=e.Id AND p.[Key]=v.PermissionKey;
