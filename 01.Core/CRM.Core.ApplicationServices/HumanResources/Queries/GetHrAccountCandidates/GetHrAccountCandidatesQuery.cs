using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.HumanResources.Abstractions;
using CRM.Core.Domain.HumanResources.Repositories;

namespace CRM.Core.ApplicationServices.HumanResources.Queries.GetHrAccountCandidates;

public sealed record GetHrAccountCandidatesQuery(Guid EmployeeId, string Search) : IQuery<IReadOnlyList<EmployeeAccountCandidate>>;

public sealed class GetHrAccountCandidatesQueryHandler(IHrEmployeeAccess access, IEmployeeProfileRepository profiles)
    : IQueryHandler<GetHrAccountCandidatesQuery, IReadOnlyList<EmployeeAccountCandidate>>
{
    public async Task<IReadOnlyList<EmployeeAccountCandidate>> HandleAsync(GetHrAccountCandidatesQuery query, CancellationToken ct)
    {
        var rights = await access.GetAsync(ct);
        if (!rights.CanView || !rights.CanCreate || string.IsNullOrWhiteSpace(rights.ActorId) ||
            !rights.ViewEmployeeIds.Contains(query.EmployeeId) || !rights.EditEmployeeIds.Contains(query.EmployeeId))
            return null;
        var profile = await profiles.GetAsync(query.EmployeeId, rights.ViewEmployeeIds, ct);
        if (profile == null || profile.HasAccount) return null;
        var search = query.Search?.Trim() ?? "";
        if (search.Length > 100) search = search[..100];
        return await profiles.GetCandidatesAsync(rights.ImportAccountIds, ct, search);
    }
}
