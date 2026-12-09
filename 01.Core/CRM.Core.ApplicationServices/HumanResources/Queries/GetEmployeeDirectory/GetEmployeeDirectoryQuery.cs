using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.HumanResources.Abstractions;
using CRM.Core.Domain.HumanResources.Repositories;
using CRM.Core.ApplicationServices.HumanResources.Services;
using CRM.Core.Domain.HumanResources.Services;

namespace CRM.Core.ApplicationServices.HumanResources.Queries.GetEmployeeDirectory;

public sealed record GetEmployeeDirectoryQuery(string Search, int Page, Guid? EmployeeId, int ContractPage = 1,
    EmployeeDirectorySort Sort = EmployeeDirectorySort.PersonnelCode, string Editor = null, int HistoryPage = 1,
    HrDirectoryFilter Filter = HrDirectoryFilter.All, int PageSize = 20, int HistoryPageSize = 20,
    HrCareerHistorySort HistorySort = HrCareerHistorySort.EffectiveNewest, int EmploymentHistoryPage = 1, int AssignmentHistoryPage = 1,
    bool IncludeCreateCandidates = true, bool EditorOnly = false, bool LazyEditor = false)
    : IQuery<EmployeeDirectoryPage>;

public sealed record EmployeeDirectoryPage(bool CanView, bool CanCreate, bool CanEdit, bool CanViewContracts,
    string Search, int Page, bool HasNextPage, IReadOnlyList<EmployeeDirectoryItem> Employees,
    EmployeeProfileDetail Selected, IReadOnlyList<EmployeeAccountCandidate> Candidates,
    IReadOnlyList<EmploymentContractItem> Contracts, bool CanCreateContract, bool CanEditContract,
    bool CanApproveContract, bool CanTerminateContract, DateOnly? BusinessDate, int ContractPage, bool HasNextContractPage,
    bool CanUploadEducationOnCreate, bool CanViewEducationDocument, bool CanEditEducationDocument)
{
    public bool CanManageLinkedAccount { get; init; }
    public bool CanManageAccountLink { get; init; }
    public EmployeeDirectorySort Sort { get; init; }
    public HrOrganizationCatalog? Organization { get; init; }
    public HrCareerState CareerState { get; init; }
    public IReadOnlyList<string> EmploymentTypes { get; init; } = [];
    public IReadOnlyList<HrOrganizationPerson> Managers { get; init; } = [];
    public IReadOnlyList<HrCareerHistoryItem> CareerHistory { get; init; } = [];
    public IReadOnlyList<EmploymentHistoryItem> EmploymentPeriods { get; init; } = [];
    public IReadOnlyList<EmployeeAssignmentItem> AssignmentPeriods { get; init; } = [];
    public int HistoryPage { get; init; } = 1;
    public bool HasNextHistoryPage { get; init; }
    public int HistoryPageSize { get; init; } = 20;
    public int HistoryCount { get; init; }
    public int HistoryTotalPages => HistoryPageSize == 0 ? 1 : Math.Max(1, (HistoryCount - 1) / HistoryPageSize + 1);
    public int HistoryFirstRow => HistoryCount == 0 ? 0 : (HistoryPage - 1) * HistoryPageSize + 1;
    public int HistoryLastRow => HistoryPageSize == 0 ? HistoryCount : (int)Math.Min((long)HistoryPage * HistoryPageSize, HistoryCount);
    public HrCareerHistorySort HistorySort { get; init; }
    public int EmploymentHistoryPage { get; init; } = 1;
    public int AssignmentHistoryPage { get; init; } = 1;
    public bool HasNextEmploymentHistoryPage { get; init; }
    public bool HasNextAssignmentHistoryPage { get; init; }
    public int WarningDays { get; init; } = 30;
    public HrDirectoryFilter Filter { get; init; }
    public int ResultCount { get; init; }
    public int PageSize { get; init; } = 20;
    public int TotalPages => ResultCount == 0 ? 1 : (ResultCount - 1) / PageSize + 1;
    public IReadOnlyDictionary<HrDirectoryFilter, int> Statistics { get; init; } = new Dictionary<HrDirectoryFilter, int>();
    public IReadOnlyDictionary<Guid, HrContractGap> ContractGaps { get; init; } = new Dictionary<Guid, HrContractGap>();
    public IReadOnlySet<Guid> ContractReviewEmployeeIds { get; init; } = new HashSet<Guid>();
    public IReadOnlySet<Guid> ExpiringContractEmployeeIds { get; init; } = new HashSet<Guid>();
}

public sealed class GetEmployeeDirectoryQueryHandler(IHrEmployeeAccess access,
    IEmployeeDirectoryReadRepository directory, IEmployeeProfileRepository profiles,
    IEmploymentContractReadRepository contracts, IHrOrganizationRepository organization, IHrCareerRepository career)
    : IQueryHandler<GetEmployeeDirectoryQuery, EmployeeDirectoryPage>
{
    private const int PageSize = 20;

    public async Task<EmployeeDirectoryPage> HandleAsync(GetEmployeeDirectoryQuery query, CancellationToken ct)
    {
        var rights = await access.GetAsync(ct);
        var search = query.Search?.Trim() ?? "";
        if (search.Length > 100) search = search[..100];
        var page = Math.Max(1, query.Page);
        var pageSize = query.PageSize is 10 or 20 or 25 or 50 or 100 ? query.PageSize : PageSize;
        if (!rights.CanView || string.IsNullOrWhiteSpace(rights.ActorId))
            return new(false, false, false, false, "", 1, false, [], null, [], [], false, false, false, false, null, 1, false, false, false, false);

        var businessDate = HrBusinessDate.Today();
        var lazyEditor = query.EditorOnly || query.LazyEditor;
        var loadEmployment = !lazyEditor || query.Editor is "employment" or "career";
        var loadOrganization = !lazyEditor || query.Editor == "organization";
        var contractsOnly = query.EditorOnly && query.Editor == "contracts";
        var warningDays = query.EditorOnly && !contractsOnly ? 30 : await organization.GetWarningDaysAsync(ct);
        var indicators = query.EditorOnly ? Array.Empty<HrDirectoryIndicators>() :
            await directory.GetIndicatorsAsync(rights.ViewEmployeeIds, rights.ContractViewEmployeeIds,
                businessDate, warningDays, ct);
        var filter = Enum.IsDefined(query.Filter) ? query.Filter : HrDirectoryFilter.All;
        var statistics = Enum.GetValues<HrDirectoryFilter>().ToDictionary(key => key, key => indicators.Count(x => x.Matches(key)));
        var filteredIds = indicators.Where(x => x.Matches(filter)).Select(x => x.EmployeeId).ToArray();
        var resultCount = query.EditorOnly || string.IsNullOrEmpty(search) ? filteredIds.Length : await directory.CountAsync(filteredIds, search, ct);
        var totalPages = resultCount == 0 ? 1 : (resultCount - 1) / pageSize + 1;
        if (!contractsOnly) page = Math.Min(page, totalPages);
        var rows = query.EditorOnly ? Array.Empty<EmployeeDirectoryItem>() :
            await directory.SearchAsync(filteredIds, search, query.Sort, businessDate,
                (page - 1) * pageSize, pageSize, ct);
        var selected = query.EmployeeId.HasValue
            ? await profiles.GetAsync(query.EmployeeId.Value, rights.ViewEmployeeIds, ct) : null;
        var canEdit = selected != null && rights.EditEmployeeIds.Contains(selected.Id);
        var canViewContracts = selected != null && rights.ContractViewEmployeeIds.Contains(selected.Id);
        var contractPage = Math.Clamp(query.ContractPage, 1, 100000);
        var contractRows = canViewContracts && (!query.EditorOnly || contractsOnly)
            ? await contracts.GetEmployeeContractsAsync(selected.Id, rights.ContractViewEmployeeIds, (contractPage - 1) * PageSize, PageSize + 1, ct)
            : Array.Empty<EmploymentContractItem>();
        var candidates = Array.Empty<EmployeeAccountCandidate>();
        var result = new EmployeeDirectoryPage(true, rights.CanCreate, canEdit, canViewContracts, search, page, page < totalPages,
            rows, selected, candidates, contractRows.Take(PageSize).ToArray(),
            canViewContracts && rights.ContractCreateEmployeeIds.Contains(selected.Id),
            canViewContracts && rights.ContractEditEmployeeIds.Contains(selected.Id),
            canViewContracts && rights.ContractApproveEmployeeIds.Contains(selected.Id),
            canViewContracts && rights.ContractTerminateEmployeeIds.Contains(selected.Id),
            businessDate, contractPage, contractRows.Count > PageSize,
            rights.CanCreate && rights.CanUploadEducationOnCreate,
            selected != null && rights.EducationDocumentViewIds.Contains(selected.Id),
            canEdit && rights.EducationDocumentEditIds.Contains(selected.Id))
        {
            CanManageAccountLink = canEdit && rights.CanCreate && selected != null &&
                (!selected.HasAccount || (selected.Account is { IsEmployee: true } linked &&
                    rights.ImportAccountIds.Contains(linked.Id) && linked.Id != rights.ActorId)),
            CanManageLinkedAccount = canEdit && selected?.Account is { IsEmployee: true } account &&
                rights.ImportAccountIds.Contains(account.Id) && account.Id != rights.ActorId,
            Sort = query.Sort,
            Organization = canEdit && loadOrganization ? await organization.GetCatalogAsync(ct) : null,
            Managers = canEdit && loadOrganization ? await career.GetPeopleAsync(rights.ViewEmployeeIds, ct) : [],
            CareerState = selected != null && (loadEmployment || loadOrganization) ? await career.GetStateAsync(selected.Id, rights.ViewEmployeeIds, businessDate, ct) : null,
            EmploymentTypes = canEdit && loadEmployment ? await career.GetEmploymentTypesAsync(rights.ViewEmployeeIds, ct) : [],
            WarningDays = warningDays,
            Filter = filter,
            ResultCount = resultCount,
            PageSize = pageSize,
            Statistics = statistics,
            ContractReviewEmployeeIds = indicators.Where(x => x.CanReviewContracts).Select(x => x.EmployeeId).ToHashSet(),
            ExpiringContractEmployeeIds = indicators.Where(x => x.Matches(HrDirectoryFilter.Expiring)).Select(x => x.EmployeeId).ToHashSet(),
            ContractGaps = indicators.Where(x => x.ContractGap != HrContractGap.None)
                .ToDictionary(x => x.EmployeeId, x => x.ContractGap)
        };
        return selected != null && query.Editor == "history"
            ? await HrCareerHistoryReader.ReadAsync(result, rights.ViewEmployeeIds, directory, career,
                query.HistoryPage, query.HistoryPageSize, query.HistorySort, query.EmploymentHistoryPage, query.AssignmentHistoryPage, ct)
            : result;
    }
}
