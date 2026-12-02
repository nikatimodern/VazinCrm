#nullable enable
using System;
using System.Linq;
using System.Linq.Expressions;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.CallRecordings.Entities;

namespace CRM.Core.Domain.AccessCatalog.Policies;

public static class CallRecordingAccessRules
{
    public static Expression<Func<CallRecording, bool>> For(DealOwnerAccess owners, string action)
    {
        var unrestricted = owners.AllowedOwnerIds == null;
        var allowed = (owners.AllowedOwnerIds ?? []).Select(id => id.ToUpperInvariant()).ToArray();
        var excluded = owners.ExcludedOwnerIds.Select(id => id.ToUpperInvariant()).ToArray();
        Expression<Func<CallRecording, bool>> filter = row =>
            (unrestricted || allowed.Contains((row.DestinationUserId ?? "").ToUpper()) ||
             row.Participants.Any(person => allowed.Contains((person.UserId ?? "").ToUpper()))) &&
            !excluded.Contains((row.DestinationUserId ?? "").ToUpper()) &&
            !row.Participants.Any(person => excluded.Contains((person.UserId ?? "").ToUpper()));
        return filter;
    }
}
