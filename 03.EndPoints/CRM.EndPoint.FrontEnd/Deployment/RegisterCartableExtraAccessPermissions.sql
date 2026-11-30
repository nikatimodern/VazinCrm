-- UserConnection / UserContextDb only. Preview first; set @Apply=1 to apply.
-- Existing role grants and personalized overrides are never overwritten.
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @Apply bit=0;
IF OBJECT_ID(N'dbo.AccessPermissions',N'U') IS NULL OR COL_LENGTH(N'dbo.AccessRolePermissions',N'Scope') IS NULL
 THROW 51150,'Apply AccessCatalog migrations first.',1;
DECLARE @Permissions TABLE(EntityKey nvarchar(100),PermissionKey nvarchar(100),Title nvarchar(200),[Description] nvarchar(500),SupportsScope bit);
INSERT INTO @Permissions VALUES
(N'PreFactor',N'ExportExcel',N'خروجی اکسل',N'خروجی اکسل پیش‌فاکتور',1),
(N'Factor',N'ExportExcel',N'خروجی اکسل',N'خروجی اکسل فاکتور',1),
(N'PreFactor',N'ChangeSalesExpert',N'تغییر کارشناس فروش',N'تغییر کارشناس فروش پیش‌فاکتور و فروشنده فاکتورهای مرتبط',1),
(N'PreFactor',N'ChangeSupplyExpert',N'تغییر کارشناس تأمین',N'تغییر کارشناس تأمین پیش‌فاکتور',1),
(N'Accountancy',N'ExportExternal',N'ارتباط مالی',N'مدیریت ارتباط مالی واریزی با نرم‌افزار حسابداری',1);
DECLARE @Grants TABLE(RoleName nvarchar(256),EntityKey nvarchar(100),PermissionKey nvarchar(100),Scope tinyint);
INSERT INTO @Grants VALUES
(N'مدیر ارشد',N'PreFactor',N'ExportExcel',2),
(N'مدیر عامل',N'PreFactor',N'ExportExcel',2),
(N'مدیر اجرایی',N'PreFactor',N'ExportExcel',2),
(N'مدیر فروش',N'PreFactor',N'ExportExcel',2),
(N'کارشناس فروش',N'PreFactor',N'ExportExcel',1),
(N'مدیر تامین',N'PreFactor',N'ExportExcel',2),
(N'کارشناس تامین',N'PreFactor',N'ExportExcel',1),
(N'مدیر مالی',N'PreFactor',N'ExportExcel',2),
(N'کارشناس مالی',N'PreFactor',N'ExportExcel',2),
(N'مدیر ارشد',N'Factor',N'ExportExcel',2),
(N'مدیر فروش',N'Factor',N'ExportExcel',2),
(N'مدیر مالی',N'Factor',N'ExportExcel',2),
(N'مدیر تامین',N'Factor',N'ExportExcel',2),
(N'مدیر ارشد',N'PreFactor',N'ChangeSalesExpert',2),
(N'مدیر ارشد',N'PreFactor',N'ChangeSupplyExpert',2),
(N'مدیر ارشد',N'Accountancy',N'ExportExternal',2),
(N'مدیر عامل',N'Accountancy',N'ExportExternal',2),
(N'مدیر مالی',N'Accountancy',N'ExportExternal',2),
(N'کارشناس مالی',N'Accountancy',N'ExportExternal',2);
IF EXISTS(SELECT 1 FROM @Permissions v WHERE NOT EXISTS(SELECT 1 FROM dbo.AccessEntities e WHERE e.[Key]=v.EntityKey AND e.IsActive=1))
 THROW 51151,'Activate the three existing entities first.',1;
IF @Apply=1
BEGIN TRY
 BEGIN TRANSACTION;
 INSERT INTO dbo.AccessPermissions(Id,AccessEntityId,[Key],Title,[Description],IsActive,SupportsScope,CreatedAtUtc)
 SELECT NEWID(),e.Id,v.PermissionKey,v.Title,v.[Description],1,v.SupportsScope,SYSUTCDATETIME()
 FROM @Permissions v JOIN dbo.AccessEntities e ON e.[Key]=v.EntityKey
 WHERE NOT EXISTS(SELECT 1 FROM dbo.AccessPermissions p WHERE p.AccessEntityId=e.Id AND p.[Key]=v.PermissionKey);
 INSERT INTO dbo.AccessRolePermissions(RoleId,AccessPermissionId,Scope)
 SELECT r.Id,p.Id,v.Scope FROM @Grants v JOIN dbo.AspNetRoles r ON r.Name=v.RoleName
 JOIN dbo.AccessEntities e ON e.[Key]=v.EntityKey JOIN dbo.AccessPermissions p ON p.AccessEntityId=e.Id AND p.[Key]=v.PermissionKey AND p.IsActive=1
 WHERE NOT EXISTS(SELECT 1 FROM dbo.AccessRolePermissions g WHERE g.RoleId=r.Id AND g.AccessPermissionId=p.Id);
 COMMIT TRANSACTION;
END TRY
BEGIN CATCH
 IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
 THROW;
END CATCH;
SELECT v.*,p.Id AS ExistingPermissionId,p.IsActive,p.SupportsScope AS RegisteredSupportsScope
FROM @Permissions v JOIN dbo.AccessEntities e ON e.[Key]=v.EntityKey
LEFT JOIN dbo.AccessPermissions p ON p.AccessEntityId=e.Id AND p.[Key]=v.PermissionKey;
SELECT v.*,r.Id AS ExistingRoleId,g.Scope AS ExistingScope
FROM @Grants v LEFT JOIN dbo.AspNetRoles r ON r.Name=v.RoleName
JOIN dbo.AccessEntities e ON e.[Key]=v.EntityKey LEFT JOIN dbo.AccessPermissions p ON p.AccessEntityId=e.Id AND p.[Key]=v.PermissionKey
LEFT JOIN dbo.AccessRolePermissions g ON g.RoleId=r.Id AND g.AccessPermissionId=p.Id;
