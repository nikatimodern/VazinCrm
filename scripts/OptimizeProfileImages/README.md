# Profile image migration (offline, Windows / .NET 10)

Use this utility on a test copy first, with the published application's actual wwwroot and its Identity database (UserConnection, not the CRM business database).

The utility shares the application's WebP optimizer. It defaults to read-only preview, uses the current file when available, falls back to the legacy binary, and reports aggregate counts/bytes. It does not process unrelated files. The temporary legacy binary copy is kept consistent with the final WebP until all consumers have been audited.

## Prerequisites

- Take a verified SQL backup and a backup of Uploaded/UserImg.
- Ensure IIS has read/write access to the profile directory after migration.
- Stop application traffic during apply. Do not run during active profile updates.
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

## Remaining compatibility gate

Do not drop PersonImage or bulk-clear the column until all consumers (including direct data exports, legacy API clients and integration code) have been audited. Source inventory is reported in the AccLevel workflow; no schema migration or database operation is performed by publishing the application.
