#nullable enable
using System;
using System.Collections.Generic;
using CRM.Core.Domain.AccessCatalog.Policies;

namespace CRM.Core.Domain.AccessCatalog.Repositories;

public sealed record PermissionRoleAssignment(string Id, string Name, byte Scope, int MemberCount, string Revision,
    PermissionAssignmentConditions? Conditions = null);
public sealed record PermissionUserAssignment(string Id, string Name, string UserName, byte Scope, byte ViewScope,
    bool? IsAllowed, byte OverrideScope, IReadOnlyList<string> Sources, IReadOnlyList<AccessScopeUser> SelectedUsers,
    bool CanManage, string Revision, PermissionAssignmentConditions? Conditions = null);
public sealed record PermissionAssignmentSummary(int RoleCount, int DirectGrantCount, int DenyCount, int UserCount);
public sealed record PermissionAssignments(Guid Id, string Title, string FullKey, bool IsActive, bool SupportsScope,
    bool SupportsSelectedUsers, PermissionAssignmentSummary Summary, IReadOnlyList<PermissionRoleAssignment> Roles,
    IReadOnlyList<PermissionUserAssignment> Users, int Total, int Page, int TotalPages,
    IReadOnlyList<PermissionConditionType>? ConditionTypes = null,
    IReadOnlyList<PermissionConditionGroup>? DefaultGroups = null, bool GrantToAllAccounts = false);
public sealed record PermissionGrantDraft(Guid PermissionId, string TargetType, string TargetId, string ExpectedRevision,
    bool? IsAllowed, byte Scope, string[]? SelectedUserIds, PermissionAssignmentConditions? Conditions = null);
public sealed record PermissionGrantWriteResult(bool Success, bool Conflict = false, bool NotFound = false, string? Error = null, bool Forbidden = false);

public sealed record PermissionRulesDraft(Guid PermissionId, string ExpectedRevision, PermissionRuleSettings? Settings);
public sealed record PermissionRuleImpact(int Users, int RoleAssignments, int PersonalAssignments, IReadOnlyList<string> Permissions);
public sealed record PermissionRulesEditor(string Revision, PermissionRuleSettings? Settings,
    IReadOnlyList<PermissionConditionGroup> BuiltInDefaults, IReadOnlyList<PermissionDependency> BuiltInDependencies,
    IReadOnlyList<PermissionDependency> DependencyChoices, PermissionRuleImpact Impact, bool RequiresRepair);
public sealed record PermissionRulesWriteResult(PermissionGrantWriteResult Result, string[]? AffectedUsers = null);
