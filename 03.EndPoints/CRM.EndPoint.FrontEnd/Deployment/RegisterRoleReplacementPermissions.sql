-- UserContextDb. Preview first, then set @Apply=1. Existing grants are preserved.
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @Apply bit=0;
DECLARE @Permissions TABLE(EntityKey nvarchar(100),PermissionKey nvarchar(100),Title nvarchar(200),[Description] nvarchar(500),SupportsScope bit);
INSERT INTO @Permissions VALUES
(N'Warehouse',N'ManageSystem',N'مدیریت انبارهای سیستمی',N'مدیریت انبار اصلی و استثناهای گردش سیستمی',0),
(N'ASetting',N'ManageAccess',N'مدیریت کاربران، نقش‌ها و سطح دسترسی',N'مدیریت کاربران، نقش‌ها و سطح دسترسی',0),
(N'ASetting',N'ViewRecycleBin',N'مشاهده سطل بازیافت',N'مشاهده سطل بازیافت',0),
(N'ASetting',N'RestoreRecycleBin',N'بازیابی از سطل بازیافت',N'بازیابی از سطل بازیافت',0),
(N'ASetting',N'ManageTaxation',N'مدیریت سامانه مودیان',N'مدیریت سامانه مودیان',0),
(N'Supply',N'ViewProfit',N'مشاهده گزارش سود',N'مشاهده گزارش سود',0),
(N'Supply',N'ViewDemand',N'مشاهده گزارش مطالبات',N'مشاهده گزارش مطالبات',0);
DECLARE @Grants TABLE(RoleName nvarchar(256),EntityKey nvarchar(100),PermissionKey nvarchar(100),Scope tinyint);
INSERT INTO @Grants VALUES
(N'مدیر ارشد',N'Warehouse',N'ManageSystem',2),
(N'مدیر ارشد',N'ASetting',N'ManageAccess',2),
(N'مدیر ارشد',N'ASetting',N'ViewRecycleBin',2),
(N'مدیر ارشد',N'ASetting',N'RestoreRecycleBin',2),
(N'مدیر ارشد',N'ASetting',N'ManageTaxation',2),
(N'مدیر ارشد',N'Supply',N'ViewProfit',2),
(N'مدیر اجرایی',N'Supply',N'ViewProfit',2),
(N'مدیر ارشد',N'Supply',N'ViewDemand',2),
(N'مدیر اجرایی',N'Supply',N'ViewDemand',2),
(N'مدیر مالی',N'Supply',N'ViewDemand',2),
(N'کارشناس مالی',N'Supply',N'ViewDemand',2);
IF EXISTS(SELECT 1 FROM @Permissions v WHERE NOT EXISTS(SELECT 1 FROM dbo.AccessEntities e WHERE e.[Key]=v.EntityKey AND e.IsActive=1)) THROW 51153,'Required catalog entities must be active.',1;
IF @Apply=1
BEGIN TRY
 BEGIN TRANSACTION;
 INSERT INTO dbo.AccessPermissions(Id,AccessEntityId,[Key],Title,[Description],IsActive,SupportsScope,CreatedAtUtc)
 SELECT NEWID(),e.Id,v.PermissionKey,v.Title,v.[Description],1,v.SupportsScope,SYSUTCDATETIME() FROM @Permissions v JOIN dbo.AccessEntities e ON e.[Key]=v.EntityKey
 WHERE NOT EXISTS(SELECT 1 FROM dbo.AccessPermissions p WHERE p.AccessEntityId=e.Id AND p.[Key]=v.PermissionKey);
 INSERT INTO dbo.AccessRolePermissions(RoleId,AccessPermissionId,Scope)
 SELECT r.Id,p.Id,v.Scope FROM @Grants v JOIN dbo.AspNetRoles r ON r.Name=v.RoleName JOIN dbo.AccessEntities e ON e.[Key]=v.EntityKey AND e.IsActive=1 JOIN dbo.AccessPermissions p ON p.AccessEntityId=e.Id AND p.[Key]=v.PermissionKey AND p.IsActive=1
 WHERE NOT EXISTS(SELECT 1 FROM dbo.AccessRolePermissions g WHERE g.RoleId=r.Id AND g.AccessPermissionId=p.Id);
 COMMIT TRANSACTION;
END TRY
BEGIN CATCH
 IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
 THROW;
END CATCH;
SELECT v.*,p.Id AS ExistingPermissionId FROM @Permissions v JOIN dbo.AccessEntities e ON e.[Key]=v.EntityKey LEFT JOIN dbo.AccessPermissions p ON p.AccessEntityId=e.Id AND p.[Key]=v.PermissionKey;
SELECT v.*,r.Id AS RoleId,g.Scope AS ExistingScope FROM @Grants v LEFT JOIN dbo.AspNetRoles r ON r.Name=v.RoleName JOIN dbo.AccessEntities e ON e.[Key]=v.EntityKey LEFT JOIN dbo.AccessPermissions p ON p.AccessEntityId=e.Id AND p.[Key]=v.PermissionKey LEFT JOIN dbo.AccessRolePermissions g ON g.RoleId=r.Id AND g.AccessPermissionId=p.Id;
