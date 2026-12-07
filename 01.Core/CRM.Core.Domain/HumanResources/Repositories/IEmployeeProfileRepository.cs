using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using CRM.Core.Domain.HumanResources.Entities;

namespace CRM.Core.Domain.HumanResources.Repositories;

public sealed record EmployeeProfileDetail(Guid Id, string PersonnelCode, string FirstName, string LastName,
    bool HasAccount, byte[] RowVersion, EmployeePersonalDetails PersonalDetails, bool HasEducationDocument = false)
{
    public string PersonImageUrl { get; init; }
    public string AccountDisplayName { get; init; }
    public HrLinkedAccount Account { get; init; }
}
public sealed record HrLinkedAccount(string Id, string UserName, string Title, string Position, bool HasPassword, bool Enabled, bool IsEmployee);
public sealed record EmployeeAccountCandidate(string Id, string FirstName, string LastName)
{
    public string UserName { get; init; }
}
public enum HrAccountOperation { Create = 1, Link = 2, Unlink = 3 }
public sealed record HrAccountChange(Guid EmployeeId, HrAccountOperation Operation, byte[] RowVersion,
    string AccountId, string UserName, string PhoneNumber, string Email, string Password);
public sealed record HrAccountChangeResult(EmployeeSaveStatus Status, string Message = null,
    EmployeeAccountCandidate Account = null, byte[] RowVersion = null);
public sealed record CreateEmployeeProfileInput(string FirstName, string LastName, string AppUserId, EmployeePersonalDetails PersonalDetails, byte[] EducationDocument);
public sealed record EditEmployeeProfileInput(Guid Id, string FirstName, string LastName, byte[] RowVersion, EmployeePersonalDetails PersonalDetails, byte[] EducationDocument);
public enum EmployeeSaveStatus { Saved, Invalid, Denied, NotFound, Conflict }
public enum EmployeeConflictField { None, PersonnelCode, NationalCode, Account, ConcurrentChange, Retry, BirthCertificateNumber }
public sealed record EmployeeSaveResult(EmployeeSaveStatus Status, Guid? Id = null)
{
    public EmployeeConflictField ConflictField { get; init; }
    public Guid? ConflictingEmployeeId { get; init; }
    public string ConflictingEmployeeName { get; init; }
    public string ConflictingPersonnelCode { get; init; }
}

public sealed record EmployeeEducationDocument(byte[] Content, string ContentType);

public interface IEmployeeProfileRepository
{
    Task<EmployeeEducationDocument> GetEducationDocumentAsync(Guid id, IReadOnlyCollection<Guid> allowedIds, CancellationToken ct);
    Task<string> GetLinkedAccountIdAsync(Guid id, IReadOnlyCollection<Guid> allowedIds, CancellationToken ct);
    Task<EmployeeProfileDetail> GetAsync(Guid id, IReadOnlyCollection<Guid> allowedIds, CancellationToken ct);
    Task<IReadOnlyList<EmployeeAccountCandidate>> GetCandidatesAsync(IReadOnlyCollection<string> allowedAccountIds, CancellationToken ct, string search = null);
    Task<HrAccountChangeResult> ChangeAccountAsync(HrAccountChange change, string actorId,
        IReadOnlyCollection<Guid> allowedEmployeeIds, IReadOnlyCollection<string> allowedAccountIds, CancellationToken ct);
    Task<EmployeeSaveResult> CreateAsync(CreateEmployeeProfileInput input, string actorId,
        IReadOnlyCollection<string> allowedAccountIds, CancellationToken ct);
    Task<EmployeeSaveResult> EditAsync(EditEmployeeProfileInput input, string actorId,
        IReadOnlyCollection<Guid> allowedIds, CancellationToken ct);
}
