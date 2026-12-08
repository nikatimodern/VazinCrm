SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @Entity uniqueidentifier = (SELECT Id FROM dbo.AccessEntities WHERE [Key] = N'Accountancy');
IF @Entity IS NULL THROW 51000, 'Register Accountancy before its Excel export permission.', 1;
IF EXISTS (SELECT 1 FROM dbo.AccessPermissions WHERE AccessEntityId = @Entity AND [Key] = N'ExportExcel' AND (SupportsScope = 1 OR GrantToAllAccounts = 1))
    THROW 51000, 'Existing Accountancy.ExportExcel has an incompatible permission definition.', 1;
IF NOT EXISTS (SELECT 1 FROM dbo.AccessPermissions WHERE AccessEntityId = @Entity AND [Key] = N'ExportExcel')
    INSERT dbo.AccessPermissions (Id, AccessEntityId, [Key], Title, [Description], IsActive, SupportsScope, GrantToAllAccounts, CreatedAtUtc)
    VALUES (NEWID(), @Entity, N'ExportExcel', N'خروجی اکسل', N'خروجی اکسل صورتحساب‌های قابل مشاهده', 1, 0, 0, SYSUTCDATETIME());
DECLARE @PermissionId uniqueidentifier = (
    SELECT Id FROM dbo.AccessPermissions
    WHERE AccessEntityId = @Entity AND [Key] = N'ExportExcel'
);
-- Assign the non-scoped action; View continues to restrict exported records.
INSERT INTO dbo.AccessRolePermissions (RoleId, AccessPermissionId, Scope)
SELECT r.Id, @PermissionId, CONVERT(tinyint, 2)
FROM dbo.AspNetRoles r
WHERE r.Name IN (N'مدیر ارشد', N'مدیر مالی', N'کارشناس مالی')
AND NOT EXISTS (
    SELECT 1 FROM dbo.AccessRolePermissions rp
    WHERE rp.RoleId = r.Id AND rp.AccessPermissionId = @PermissionId
);
COMMIT TRANSACTION;
