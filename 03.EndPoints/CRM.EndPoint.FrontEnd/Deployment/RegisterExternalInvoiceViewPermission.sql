-- UserContextDb only. Preview by default. Run after RegisterCartableExtraAccessPermissions.sql.
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @Apply bit=0;
DECLARE @EntityId uniqueidentifier=(SELECT Id FROM dbo.AccessEntities WHERE [Key]=N'Factor' AND IsActive=1);
IF @EntityId IS NULL THROW 51152,'Factor entity must be registered and active.',1;
DECLARE @Roles TABLE(RoleName nvarchar(256));
INSERT INTO @Roles VALUES (N'مدیر ارشد'),(N'مدیر عامل'),(N'مدیر اجرایی'),(N'مدیر فروش'),(N'کارشناس فروش'),(N'مدیر تامین'),(N'کارشناس تامین'),(N'مدیر مالی'),(N'کارشناس مالی');
IF @Apply=1
BEGIN TRY
 BEGIN TRANSACTION;
 IF NOT EXISTS(SELECT 1 FROM dbo.AccessPermissions WHERE AccessEntityId=@EntityId AND [Key]=N'ViewExternal')
 INSERT INTO dbo.AccessPermissions(Id,AccessEntityId,[Key],Title,[Description],IsActive,SupportsScope,CreatedAtUtc)
 VALUES(NEWID(),@EntityId,N'ViewExternal',N'مشاهده فاکتور نرم‌افزارهای خارجی',N'مشاهده و چاپ فاکتورهای خارجی با یا بدون مپینگ',1,0,SYSUTCDATETIME());
 INSERT INTO dbo.AccessRolePermissions(RoleId,AccessPermissionId,Scope)
 SELECT r.Id,p.Id,2 FROM @Roles v JOIN dbo.AspNetRoles r ON r.Name=v.RoleName
 JOIN dbo.AccessPermissions p ON p.AccessEntityId=@EntityId AND p.[Key]=N'ViewExternal' AND p.IsActive=1
 WHERE NOT EXISTS(SELECT 1 FROM dbo.AccessRolePermissions g WHERE g.RoleId=r.Id AND g.AccessPermissionId=p.Id);
 COMMIT TRANSACTION;
END TRY
BEGIN CATCH
 IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
 THROW;
END CATCH;
SELECT p.Id,p.[Key],p.Title,p.IsActive,p.SupportsScope FROM dbo.AccessPermissions p WHERE p.AccessEntityId=@EntityId AND p.[Key]=N'ViewExternal';
SELECT v.RoleName,r.Id AS RoleId,g.Scope FROM @Roles v LEFT JOIN dbo.AspNetRoles r ON r.Name=v.RoleName
 LEFT JOIN dbo.AccessPermissions p ON p.AccessEntityId=@EntityId AND p.[Key]=N'ViewExternal'
 LEFT JOIN dbo.AccessRolePermissions g ON g.RoleId=r.Id AND g.AccessPermissionId=p.Id;
