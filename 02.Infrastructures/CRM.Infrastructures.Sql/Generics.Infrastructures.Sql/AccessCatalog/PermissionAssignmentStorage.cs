#nullable enable
using System;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CRM.Core.Domain.AccessCatalog.Policies;

namespace CRM.Infrastructures.Sql.AccessCatalog;

internal static class PermissionAssignmentStorage
{
    public const int MaxLength = 4000;

    public static PermissionAssignment Read(byte scope, string? json)
    {
        if (json == null) return new(scope, PermissionConditionMode.InheritDefault);
        try
        {
            if (json.Length <= MaxLength && JsonSerializer.Deserialize<PermissionAssignmentConditions>(json) is { } config &&
                config.Mode != PermissionConditionMode.InheritDefault)
                return new(scope, config.Mode, config.Groups);
        }
        catch (JsonException)
        {
            // A corrupted stored value must never mean inherited or unrestricted access.
        }
        return new(scope, (PermissionConditionMode)(-1));
    }

    public static string? Write(PermissionAssignmentConditions? config) =>
        config == null || config.Mode == PermissionConditionMode.InheritDefault ? null : JsonSerializer.Serialize(config);

    public static string? Revision(string? stored) =>
        stored == null ? null : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stored)));
}
