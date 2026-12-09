using System.Data;
using CRM.EndPoint.FrontEnd.Services.Images;
using Microsoft.Data.SqlClient;

const string prefix = "/Uploaded/UserImg/";
const int maxSourceBytes = 64 * 1024 * 1024;
var apply = args.Contains("--apply", StringComparer.Ordinal);
var webRootArg = Option("--webroot");
var backupArg = Option("--backup");
var connectionString = Environment.GetEnvironmentVariable("VAZIN_USER_CONNECTION");
if (string.IsNullOrWhiteSpace(webRootArg) || string.IsNullOrWhiteSpace(connectionString) ||
    (apply && string.IsNullOrWhiteSpace(backupArg)))
{
    Console.Error.WriteLine("Set VAZIN_USER_CONNECTION. Specify --webroot <published wwwroot>. Preview is the default. Apply requires --apply --backup <directory outside wwwroot>.");
    return 2;
}

var webRoot = Path.GetFullPath(webRootArg);
var imageDirectory = Path.Combine(webRoot, "Uploaded", "UserImg");
if (!Directory.Exists(imageDirectory))
{
    Console.Error.WriteLine("The selected UserImg directory does not exist.");
    return 2;
}

string? backupDirectory = null;
if (apply)
{
    var backupRoot = Path.GetFullPath(backupArg!);
    var relative = Path.GetRelativePath(webRoot, backupRoot);
    if (!Path.IsPathRooted(relative) && relative != ".." &&
        !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
    {
        Console.Error.WriteLine("The backup must be outside wwwroot.");
        return 2;
    }
    backupDirectory = Path.Combine(backupRoot, "profile-images-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(backupDirectory);
}

var options = ImageOptimizationOptions.Profile with { MaxInputPixels = 64_000_000 };
var examined = 0;
var changed = 0;
var unchanged = 0;
var failed = 0;
var cleanupWarnings = 0;
long inputBytes = 0, outputBytes = 0;

await using var db = new SqlConnection(connectionString);
await db.OpenAsync();
var ids = new List<string>();
await using (var list = new SqlCommand("SELECT Id FROM dbo.AspNetUsers WHERE PersonImageUrl IS NOT NULL OR PersonImage IS NOT NULL", db))
await using (var reader = await list.ExecuteReaderAsync())
    while (await reader.ReadAsync()) ids.Add(reader.GetString(0));

Console.WriteLine(apply ? "APPLY: use only during a maintenance window, after a database backup." : "PREVIEW: no files or database rows will be changed.");
foreach (var id in ids)
{
    examined++;
    try
    {
        string? oldUrl;
        byte[]? oldImage;
        string? oldStamp;
        await using (var read = new SqlCommand("SELECT PersonImageUrl, PersonImage, ConcurrencyStamp FROM dbo.AspNetUsers WHERE Id = @id", db))
        {
            read.Parameters.Add("@id", SqlDbType.NVarChar, 450).Value = id;
            await using var row = await read.ExecuteReaderAsync();
            if (!await row.ReadAsync()) { unchanged++; continue; }
            oldUrl = row.IsDBNull(0) ? null : row.GetString(0);
            oldImage = row.IsDBNull(1) ? null : row.GetFieldValue<byte[]>(1);
            oldStamp = row.IsDBNull(2) ? null : row.GetString(2);
        }

        var oldPath = OwnedPath(oldUrl);
        if (!string.IsNullOrWhiteSpace(oldUrl) && oldPath is null)
            throw new InvalidDataException("Non-owned image URL; manual review required.");

        byte[]? source = null;
        byte[]? optimized = null;
        if (oldPath is not null && File.Exists(oldPath) && new FileInfo(oldPath).Length <= maxSourceBytes)
        {
            source = await File.ReadAllBytesAsync(oldPath);
            try { optimized = ImageOptimizer.OptimizeSquareWebp(source, options); }
            catch (InvalidDataException) { /* Fall back to the legacy binary, if available. */ }
        }

        if (optimized is null)
        {
            if (oldImage is null || oldImage.Length == 0 || oldImage.Length > maxSourceBytes)
                throw new InvalidDataException("No valid source image.");
            source = oldImage;
            optimized = ImageOptimizer.OptimizeSquareWebp(source, options);
        }

        inputBytes += source!.LongLength;
        outputBytes += optimized.LongLength;
        if (oldPath is not null && File.Exists(oldPath) &&
            string.Equals(Path.GetExtension(oldPath), ".webp", StringComparison.OrdinalIgnoreCase) &&
            ReferenceEquals(optimized, source) &&
            oldImage is not null && oldImage.AsSpan().SequenceEqual(optimized))
        {
            unchanged++;
            continue;
        }

        if (!apply) { changed++; continue; }

        if (oldPath is not null && File.Exists(oldPath))
        {
            var backup = Path.Combine(backupDirectory!, Path.GetFileName(oldPath));
            if (!File.Exists(backup)) File.Copy(oldPath, backup, overwrite: false);
        }

        var name = Guid.NewGuid().ToString("D") + ".webp";
        var newPath = Path.Combine(imageDirectory, name);
        await using (var file = new FileStream(newPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await file.WriteAsync(optimized);
        if (!(await File.ReadAllBytesAsync(newPath)).AsSpan().SequenceEqual(optimized))
        {
            File.Delete(newPath);
            throw new IOException("Written file verification failed.");
        }

        // Compare the previous state to avoid overwriting a concurrent profile change.
        // On an ambiguous SQL failure leave the new file in place for manual reconciliation.
        await using var update = new SqlCommand("""
            UPDATE dbo.AspNetUsers
            SET PersonImageUrl = @newUrl, PersonImage = @newImage, ConcurrencyStamp = @newStamp
            WHERE Id = @id
              AND (PersonImageUrl = @oldUrl OR (PersonImageUrl IS NULL AND @oldUrl IS NULL))
              AND (PersonImage = @oldImage OR (PersonImage IS NULL AND @oldImage IS NULL))
              AND (ConcurrencyStamp = @oldStamp OR (ConcurrencyStamp IS NULL AND @oldStamp IS NULL))
            """, db);
        update.Parameters.Add("@id", SqlDbType.NVarChar, 450).Value = id;
        update.Parameters.Add("@newUrl", SqlDbType.NVarChar, -1).Value = prefix + name;
        update.Parameters.Add("@newImage", SqlDbType.VarBinary, -1).Value = optimized;
        update.Parameters.Add("@newStamp", SqlDbType.NVarChar, -1).Value = Guid.NewGuid().ToString("D");
        update.Parameters.Add("@oldUrl", SqlDbType.NVarChar, -1).Value = (object?)oldUrl ?? DBNull.Value;
        update.Parameters.Add("@oldImage", SqlDbType.VarBinary, -1).Value = (object?)oldImage ?? DBNull.Value;
        update.Parameters.Add("@oldStamp", SqlDbType.NVarChar, -1).Value = (object?)oldStamp ?? DBNull.Value;
        if (await update.ExecuteNonQueryAsync() != 1)
        {
            File.Delete(newPath);
            throw new InvalidOperationException("The account changed during migration.");
        }

        changed++;
        if (oldPath is not null && File.Exists(oldPath))
        {
            try
            {
                await using var references = new SqlCommand("SELECT COUNT_BIG(*) FROM dbo.AspNetUsers WHERE PersonImageUrl = @url", db);
                references.Parameters.Add("@url", SqlDbType.NVarChar, -1).Value = oldUrl!;
                if ((long)(await references.ExecuteScalarAsync())! == 0) File.Delete(oldPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqlException)
            {
                cleanupWarnings++;
                Console.Error.WriteLine($"Row #{examined}: old file retained; verify cleanup manually.");
            }
        }
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqlException or InvalidOperationException)
    {
        failed++;
        Console.Error.WriteLine($"Row #{examined}: {ex.GetType().Name}; original database state was not intentionally removed.");
    }
}

Console.WriteLine($"Examined={examined}; {(apply ? "Changed" : "WouldChange")}={changed}; AlreadyCompliant={unchanged}; Failed={failed}; CleanupWarnings={cleanupWarnings}");
Console.WriteLine($"Input bytes={inputBytes}; Optimized bytes={outputBytes}");
return failed == 0 && cleanupWarnings == 0 ? 0 : 1;

string? Option(string name)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

string? OwnedPath(string? url)
{
    if (url is null || !url.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
    var fileName = url[prefix.Length..];
    if (fileName.Contains('/') || fileName.Contains('\\') || fileName != Path.GetFileName(fileName) ||
        !Guid.TryParseExact(Path.GetFileNameWithoutExtension(fileName), "D", out _) ||
        Path.GetExtension(fileName).ToLowerInvariant() is not (".jpg" or ".jpeg" or ".png" or ".webp"))
        return null;
    return Path.Combine(imageDirectory, fileName);
}
