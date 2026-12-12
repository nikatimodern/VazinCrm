-- UserConnection / UserContextDb only. On existing databases run before rerunning updated bootstrap scripts.
-- On a fresh database run after catalog registration; a new-key-only database is a no-op.
-- Preview first; rename in place to preserve permission ID, overrides, selected owners and conditions.
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @Apply bit = 0;
DECLARE @Entity uniqueidentifier = (SELECT Id FROM dbo.AccessEntities WHERE [Key] = N'Accountancy');
IF @Entity IS NULL THROW 51000, 'Register Accountancy first.', 1;
DECLARE @Old uniqueidentifier = (SELECT Id FROM dbo.AccessPermissions WHERE AccessEntityId = @Entity AND [Key] = N'ChangeStatus');
DECLARE @New uniqueidentifier = (SELECT Id FROM dbo.AccessPermissions WHERE AccessEntityId = @Entity AND [Key] = N'SendToFinancial');
IF @Old IS NOT NULL AND @New IS NOT NULL THROW 51000, 'Both permission keys exist; reconcile assignments before renaming.', 1;
IF @Old IS NULL AND @New IS NULL THROW 51000, 'Source permission not found.', 1;
DECLARE @Defaults TABLE (RoleName nvarchar(256), Scope tinyint);
INSERT @Defaults VALUES (N'مدیر ارشد',2),(N'مدیر فروش',2),(N'کارشناس فروش',1),
    (N'مدیر مالی',1),(N'کارشناس مالی',1),(N'کارشناس تامین',1);
SELECT DB_NAME() AS TargetDatabase, @Old AS OldPermissionId, @New AS NewPermissionId, @Apply AS ApplyRequested;
SELECT d.RoleName, g.Scope AS ExistingScope, d.Scope AS ProposedDefault
FROM @Defaults d LEFT JOIN dbo.AspNetRoles r ON r.Name = d.RoleName
LEFT JOIN dbo.AccessRolePermissions g ON g.RoleId = r.Id AND g.AccessPermissionId = COALESCE(@Old,@New);
IF @Apply = 0 OR @Old IS NULL RETURN;

BEGIN TRY
    BEGIN TRANSACTION;
    -- The rule schema is optional on historical databases. Rewrite dependency targets
    -- using exact JSON paths, not a global replacement of ChangeStatus on other entities.
    IF COL_LENGTH(N'dbo.AccessPermissions',N'RuleSettings') IS NOT NULL
    BEGIN
        EXEC sys.sp_executesql N'
            DECLARE @PermissionId uniqueidentifier, @Path nvarchar(200);
            DECLARE deps CURSOR LOCAL FAST_FORWARD FOR
                SELECT p.Id, CONCAT(N''$.Dependencies['', dep.[key], N''].Target.Action'')
                FROM dbo.AccessPermissions p
                CROSS APPLY OPENJSON(CASE WHEN ISJSON(p.RuleSettings)=1 THEN p.RuleSettings ELSE N''{}'' END, N''$.Dependencies'') dep
                WHERE JSON_VALUE(dep.value,N''$.Target.Entity'')=N''Accountancy''
                  AND JSON_VALUE(dep.value,N''$.Target.Action'')=N''ChangeStatus'';
            OPEN deps;
            FETCH NEXT FROM deps INTO @PermissionId,@Path;
            WHILE @@FETCH_STATUS=0
            BEGIN
                UPDATE dbo.AccessPermissions SET RuleSettings=JSON_MODIFY(RuleSettings,@Path,N''SendToFinancial'') WHERE Id=@PermissionId;
                FETCH NEXT FROM deps INTO @PermissionId,@Path;
            END;
            CLOSE deps;
            DEALLOCATE deps;';
    END;
    UPDATE dbo.AccessPermissions
    SET [Key]=N'SendToFinancial', Title=N'ارسال به مالی', [Description]=N'ارسال تکی یا گروهی صورتحساب برای تایید مالی'
    WHERE Id=@Old AND [Key]=N'ChangeStatus';
    IF @@ROWCOUNT <> 1 THROW 51000, 'Permission changed concurrently.', 1;

    -- Update existing role assignments once. Do not recreate revoked grants.
    UPDATE g SET Scope=d.Scope
    FROM dbo.AccessRolePermissions g JOIN dbo.AspNetRoles r ON r.Id=g.RoleId
    JOIN @Defaults d ON d.RoleName=r.Name
    WHERE g.AccessPermissionId=@Old AND g.Scope<>d.Scope;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
