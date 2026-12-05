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
}
