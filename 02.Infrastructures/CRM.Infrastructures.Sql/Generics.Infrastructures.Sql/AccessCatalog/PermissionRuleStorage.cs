#nullable enable
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using CRM.Core.Domain.AccessCatalog.Policies;

namespace CRM.Infrastructures.Sql.AccessCatalog;

internal static class PermissionRuleStorage
{
    public const int MaxLength = 4000;
    private static readonly JsonSerializerOptions Options = new()
    {
        MaxDepth = 12,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    internal static bool IsWellFormed(PermissionRuleSettings? settings) => settings != null &&
        settings.Dependencies is { Count: <= 16 } && settings.Dependencies.All(dependency =>
            dependency?.Target is { Entity.Length: > 0 and <= 64, Action.Length: > 0 and <= 64 } &&
            (dependency.Link == null || dependency.Link.Length is > 0 and <= 64)) &&
        (settings.DefaultGroups == null || settings.DefaultGroups.Count <= 16 && settings.DefaultGroups.All(group =>
            group?.Conditions is { Count: > 0 and <= 32 } && group.Conditions.All(condition =>
                condition is { Type.Length: > 0 and <= 64, Value.Length: <= 256 })) &&
            settings.DefaultGroups.Sum(group => group.Conditions.Count) <= 32);

    internal static PermissionRuleSettings? Read(string stored)
    {
        if (stored.Length > MaxLength) return null;
        try
        {
            var settings = JsonSerializer.Deserialize<PermissionRuleSettings>(stored, Options);
            return IsWellFormed(settings) ? settings : null;
        }
        catch (JsonException) { return null; }
    }

    internal static string? Write(PermissionRuleSettings? settings) => settings == null ||
        settings.DefaultGroups == null && settings.Dependencies.Count == 0 ? null : JsonSerializer.Serialize(settings, Options);
}
