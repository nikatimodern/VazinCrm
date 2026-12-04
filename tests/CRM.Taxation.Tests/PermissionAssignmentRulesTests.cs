using System.Linq.Expressions;
using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.AccessCatalog.Policies;
using Xunit;

namespace CRM.Taxation.Tests;

public sealed class PermissionAssignmentRulesTests
{
    private sealed record Document(bool Own, bool Draft);

    private static PermissionConditionGroup DraftOnly { get; } = new(PermissionConditionTarget.Record,
        [new("stage", "draft", PermissionConditionOperator.Equal)]);

    [Fact]
    public void RoleUnionDoesNotMixScopeAndCondition()
    {
        var rules = PermissionAssignmentRules.Resolve("PreFactor", true,
            [new(AccessScopes.All, PermissionConditionMode.Custom, [DraftOnly]),
             new(AccessScopes.Own, PermissionConditionMode.None)], null);
        var filter = Compose(rules);
        Document[] documents = [new(false, true), new(true, false), new(false, false)];
        Assert.Equal(documents[..2], documents.AsQueryable().Where(filter.Filter).ToArray());
        Assert.Equal(documents[..2], documents.Where(filter.Allows).ToArray());
        Assert.DoesNotContain("Invoke", filter.Filter.ToString());
    }

    [Fact]
    public void PersonalGrantReplacesRolesAndExplicitDenyWins()
    {
        PermissionAssignment[] roles = [new(AccessScopes.All, PermissionConditionMode.None)];
        var personal = new PersonalPermissionAssignment(true, new(AccessScopes.Own, PermissionConditionMode.InheritDefault));
        var allowed = Compose(PermissionAssignmentRules.Resolve("PreFactor", true, roles, personal));
        Assert.True(allowed.Allows(new(true, true)));
        Assert.False(allowed.Allows(new(true, false)));
        Assert.False(allowed.Allows(new(false, true)));
        Assert.False(Compose(PermissionAssignmentRules.Resolve("PreFactor", true, roles, personal with { IsAllowed = false }))
            .Allows(new(true, true)));
    }

    [Fact]
    public void EmptyCustomOrUnrecognizedConditionCannotAuthorize()
    {
        Assert.False(Compose([new(AccessScopes.All, PermissionConditionMode.Custom)]).Allows(new(true, true)));
        var unknown = new PermissionConditionGroup(PermissionConditionTarget.Record,
            [new("unknown", "draft", PermissionConditionOperator.Equal)]);
        Assert.False(Compose([new(AccessScopes.All, PermissionConditionMode.Custom, [DraftOnly, unknown])])
            .Allows(new(true, true)));
        Assert.True(Compose([new(AccessScopes.All, PermissionConditionMode.None)]).Allows(new(false, false)));
    }

    private static RecordAccessRule<Document> Compose(IEnumerable<PermissionAssignment> assignments) =>
        PermissionAssignmentRules.Compose<Document>(assignments, [DraftOnly],
            assignment => assignment.Scope == AccessScopes.All ? row => true : row => row.Own,
            (target, condition) => target == PermissionConditionTarget.Record && condition == DraftOnly.Conditions[0]
                ? (Expression<Func<Document, bool>>)(row => row.Draft) : null);
}
