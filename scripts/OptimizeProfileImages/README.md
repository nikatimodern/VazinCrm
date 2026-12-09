# Profile image migration (offline, Windows / .NET 10)

Use this utility on a test copy first, with the published application's actual wwwroot and its Identity database (UserConnection, not the CRM business database).

The utility shares the application's WebP optimizer. It defaults to read-only preview, uses only the current file referenced by PersonImageUrl, and reports aggregate counts/bytes. It does not process unrelated files. The final profile image is stored on disk only; the verified file URL is retained in Identity and the tool works before or after removal of the legacy binary column.

## Prerequisites

- Take a verified SQL backup and a backup of Uploaded/UserImg.
- Ensure IIS has read/write access to the profile directory after migration.
- Stop application traffic during apply and schema migration. The utility can run before or after RemoveLegacyProfileImage.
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

1. Stop IIS traffic and take verified SQL and file backups. Verify that every referenced profile file exists on disk. Any binary-only image will be lost on column removal.
2. Apply the UserContextDb migration `20261210000100_RemoveLegacyProfileImage`. It drops the redundant column even when it contains data, without modifying files or URLs.
3. Deploy the URL-only application; existing JPEG profile URLs continue to work.
4. Run preview and apply during a maintenance window, before or after schema removal. Missing or invalid files are reported without changing their URLs.
5. Verify the profile, header, chat, dashboard and reports, and keep backups.

The application no longer maps PersonImage or returns it from GetUserLogin; the repository source inventory found no active binary consumer other than the legacy account result. External clients, if any, must use PersonImageUrl. The Down migration can restore the nullable column structure, not the original bytes; restore the verified SQL/file backup if a full rollback is required.
