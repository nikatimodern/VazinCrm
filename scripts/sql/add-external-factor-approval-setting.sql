-- Run on CRMContextDb only. Default disabled; safe to repeat.
IF COL_LENGTH(N'dbo.ASettings', N'EnforceExternalFactorApproval') IS NULL
    ALTER TABLE [dbo].[ASettings] ADD [EnforceExternalFactorApproval] bit NOT NULL CONSTRAINT [DF_ASettings_EnforceExternalFactorApproval] DEFAULT (0);
ELSE IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.ASettings') AND name = N'EnforceExternalFactorApproval' AND system_type_id = TYPE_ID(N'bit') AND is_nullable = 0)
    THROW 50001, 'Existing EnforceExternalFactorApproval has an incompatible definition.', 1;
