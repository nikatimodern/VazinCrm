#nullable enable
using System;
using System.Collections.Generic;

namespace CRM.Core.Domain.AccessCatalog.Repositories;

public sealed record PermissionRoleAssignment(string Id, string Name, byte Scope, int MemberCount, string Revision);
public sealed record PermissionUserAssignment(string Id, string Name, string UserName, byte Scope, byte ViewScope,
    bool? IsAllowed, byte OverrideScope, IReadOnlyList<string> Sources, IReadOnlyList<AccessScopeUser> SelectedUsers,
    bool CanManage, string Revision);
public sealed record PermissionAssignmentSummary(int RoleCount, int DirectGrantCount, int DenyCount, int UserCount);
public sealed record PermissionAssignments(Guid Id, string Title, string FullKey, bool IsActive, bool SupportsScope,
    bool SupportsSelectedUsers, PermissionAssignmentSummary Summary, IReadOnlyList<PermissionRoleAssignment> Roles,
    IReadOnlyList<PermissionUserAssignment> Users, int Total, int Page, int TotalPages);
public sealed record PermissionGrantDraft(Guid PermissionId, string TargetType, string TargetId, string ExpectedRevision,
    bool? IsAllowed, byte Scope, string[]? SelectedUserIds);
public sealed record PermissionGrantWriteResult(bool Success, bool Conflict = false, bool NotFound = false, string? Error = null);
