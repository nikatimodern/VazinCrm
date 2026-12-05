using System;

namespace CRM.Core.Domain.HumanResources.Entities;

public enum EmployeeCareerEventKind
{
    EmploymentStarted = 1,
    EmploymentEnded,
    Rehired,
    DepartmentChanged,
    PositionChanged,
    ManagerChanged,
    EmploymentTypeChanged,
    EmploymentStatusChanged
}

public sealed class EmployeeCareerEvent
{
    private EmployeeCareerEvent() { }

    public EmployeeCareerEvent(Guid employeeId, EmployeeCareerEventKind kind, DateOnly effectiveDate,
        string previousValue, string newValue, string recordedByUserId, DateTimeOffset recordedAt)
    {
        if (employeeId == Guid.Empty) throw new ArgumentException("Employee is required.", nameof(employeeId));
        if (!Enum.IsDefined(kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        if (effectiveDate == default) throw new ArgumentOutOfRangeException(nameof(effectiveDate));
        if (recordedAt == default) throw new ArgumentOutOfRangeException(nameof(recordedAt));
        Id = Guid.NewGuid();
        EmployeeId = employeeId;
        Kind = kind;
        EffectiveDate = effectiveDate;
        PreviousValue = EmployeeProfile.Optional(previousValue, 1000, nameof(previousValue));
        NewValue = EmployeeProfile.Optional(newValue, 1000, nameof(newValue));
        RecordedByUserId = EmployeeProfile.Required(recordedByUserId, 450, nameof(recordedByUserId));
        RecordedAtUtc = recordedAt.ToUniversalTime();
    }

    public Guid Id { get; private set; }
    public Guid EmployeeId { get; private set; }
    public EmployeeCareerEventKind Kind { get; private set; }
    public DateOnly EffectiveDate { get; private set; }
    public string PreviousValue { get; private set; }
    public string NewValue { get; private set; }
    public string RecordedByUserId { get; private set; }
    public DateTimeOffset RecordedAtUtc { get; private set; }
}
