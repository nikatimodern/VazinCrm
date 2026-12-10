using CRM.Core.Domain.AccessCatalog.Policies;
using CRM.Core.Domain.Attachments.Enum;
using Xunit;

namespace CRM.Taxation.Tests;

public sealed class AttachmentAccessRulesTests
{
    [Fact]
    public void AllDeclaredAttachmentTypesHaveExactlyOneParent()
    {
        foreach (var type in Enum.GetValues<_AttachType>())
        {
            var parent = AttachmentAccessRules.ParentEntity(type);
            Assert.NotNull(parent);
            Assert.Contains(type, AttachmentAccessRules.TypesForParent(parent!));
            Assert.Single(AttachmentAccessRules.ParentEntities.Where(entity =>
                AttachmentAccessRules.TypesForParent(entity).Contains(type)));
        }
    }

    [Fact]
    public void PaymentReceiptsResolveToAccountancyAndUnknownTypesAreRejected()
    {
        Assert.Equal("Accountancy", AttachmentAccessRules.ParentEntity(_AttachType.DocPayFactor));
        Assert.Equal("Accountancy", AttachmentAccessRules.ParentEntity(_AttachType.DocPayPreFactor));
        Assert.Equal("PreFactor", AttachmentAccessRules.ParentEntity(_AttachType.AcceptedCusPreFactor));
        Assert.Null(AttachmentAccessRules.ParentEntity((_AttachType)0));
        Assert.Null(AttachmentAccessRules.ParentEntity((_AttachType)999));
        Assert.Empty(AttachmentAccessRules.TypesForParent("Unknown"));
    }

    [Fact]
    public void OnlyManualApprovalAndChatHaveIndependentPermissions()
    {
        foreach (var type in Enum.GetValues<_AttachType>())
        {
            var independent = type is _AttachType.AcceptedCusPreFactor or _AttachType.Chat;
            foreach (var action in new[] { "View", "Create", "Delete" })
                Assert.Equal(independent, AttachmentAccessRules.TryParsePermission(
                    AttachmentAccessRules.Permission(action, type), out _, out _));
        }

        Assert.Equal("Edit", AttachmentAccessRules.ParentOperation(_AttachType.SupplyFactor, "Create"));
        Assert.Equal("Create", AttachmentAccessRules.ParentOperation(_AttachType.Payment, "Create", parentCreated: true));
        Assert.Equal("Edit", AttachmentAccessRules.ParentOperation(_AttachType.DocPayPreFactor, "Delete"));
        Assert.Equal("View", AttachmentAccessRules.ParentOperation(_AttachType.UploadCustomerPf, "Create"));
        Assert.Equal("Edit", AttachmentAccessRules.ParentOperation(_AttachType.UploadSalesExpertPf, "Delete"));
        Assert.Equal("View", AttachmentAccessRules.ParentOperation(_AttachType.UploadSalesExpertPf, "Create"));
        foreach (var type in new[] { _AttachType.SupplyFactor, _AttachType.Payment, _AttachType.Cash, _AttachType.requestAmount, _AttachType.transfer,
                     _AttachType.ContractAttach, _AttachType.DocPayFactor, _AttachType.DocPayPreFactor })
        {
            Assert.Equal("View", AttachmentAccessRules.ParentOperation(type, "View"));
            Assert.Equal("Create", AttachmentAccessRules.ParentOperation(type, "Create", parentCreated: true));
            Assert.Equal("Edit", AttachmentAccessRules.ParentOperation(type, "Create"));
            Assert.Equal("Edit", AttachmentAccessRules.ParentOperation(type, "Delete"));
        }
    }
}
