# Profile image migration (offline, Windows / .NET 10)

Use this utility on a test copy first, with the published application's actual wwwroot and its Identity database (UserConnection, not the CRM business database).

The utility shares the application's WebP optimizer. It defaults to read-only preview, uses the current file when available, falls back to the legacy binary, and reports aggregate counts/bytes. It does not process unrelated files. The final profile image is stored on disk only; the verified file URL is retained in Identity and the legacy binary is cleared after successful conversion.

## Prerequisites

- Take a verified SQL backup and a backup of Uploaded/UserImg.
- Ensure IIS has read/write access to the profile directory after migration.
- Stop application traffic during apply and schema migration. Run this tool before deploying the URL-only application and before applying RemoveLegacyProfileImage.
- Set the environment variable VAZIN_USER_CONNECTION to the Identity connection string using a secure local method. Do not commit or log it.

## Preview

```powershell
dotnet run --project scripts/OptimizeProfileImages/OptimizeProfileImages.csproj -- --webroot "D:\CRM\wwwroot"
```

Preview does not write database rows or image files. Investigate failed rows before applying.

## Apply (explicit)

```powershell
dotnet run --project scripts/OptimizeProfileImages/OptimizeProfileImages.csproj -- --webroot "D:\CRM\wwwroot" --apply --backup "D:\CRM-Backups"
```

For each changed account, the tool backs up the old owned file, writes and verifies a new GUID WebP, conditionally updates the Identity row, and removes the old file only after a successful update and a reference check. Non-owned URLs and unprocessable images are not replaced. An ambiguous database failure retains the new file for manual reconciliation rather than deleting a potentially referenced file. The tool does not delete unrelated or pre-existing orphan files. Review exit code and cleanup warnings.

After applying, verify the profile, header, chat, dashboard, reports and repeated uploads on a test environment, then repeat against the intended database with approval. Keep the backups until verification is complete. Clear the connection environment variable after use.

## Deployment sequence and schema removal

1. Stop IIS traffic and take verified SQL and file backups.
2. Run preview, then apply, using the existing Identity database while its PersonImage column is still present.
3. Resolve all failures and verify converted files. The tool is safe to repeat before schema removal.
4. Confirm no binary remains: `SELECT COUNT_BIG(*) FROM dbo.AspNetUsers WHERE PersonImage IS NOT NULL;` must return zero.
5. Apply the guarded UserContextDb migration `20261210000100_RemoveLegacyProfileImage` separately, using the project's usual migration process. It refuses to drop the column while any binary remains.
6. Deploy the new URL-only application, verify the profile, header, chat, dashboard and reports, and keep backups.

The application no longer maps PersonImage or returns it from GetUserLogin; the repository source inventory found no active binary consumer other than the legacy account result. External clients, if any, must use PersonImageUrl. The Down migration can restore the nullable column structure, not the original bytes; restore the verified SQL/file backup if a full rollback is required. Never run this tool after the column is dropped.
