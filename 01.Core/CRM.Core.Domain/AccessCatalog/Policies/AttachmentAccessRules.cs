#nullable enable
using System;
using System.Linq;
using CRM.Core.Domain.Attachments.Enum;

namespace CRM.Core.Domain.AccessCatalog.Policies;

/// <summary>Allowlisted attachment-to-parent relationships. Unknown types never authorize a record.</summary>
public static class AttachmentAccessRules
{
    public static bool IsOperation(string action) => action is "View" or "Create" or "Delete";

    public static bool HasIndependentPermission(_AttachType type) =>
        type is _AttachType.AcceptedCusPreFactor or _AttachType.Chat;

    public static bool IsPreFactorReceiptUpload(_AttachType type) =>
        type is _AttachType.UploadCustomerPf or _AttachType.UploadSalesExpertPf;

    public static string ParentOperation(_AttachType type, string action, bool parentCreated = false) =>
        // Receipt submission separately verifies the customer/employee account type.
        action == "View" || (action == "Create" && IsPreFactorReceiptUpload(type))
            ? "View"
            : parentCreated && action == "Create" ? "Create" : "Edit";

    public static string Permission(string action, _AttachType type) => action + "_" + type;

    public static bool TryParsePermission(string key, out string action, out _AttachType type)
    {
        type = default;
        var separator = key.IndexOf('_');
        action = separator < 0 ? "" : key[..separator];
        return IsOperation(action) && Enum.TryParse(key[(separator + 1)..], out type) &&
            HasIndependentPermission(type) && key == Permission(action, type);
    }

    public static string? ParentEntity(_AttachType type) => type switch
    {
        _AttachType.AcceptedCusPreFactor or _AttachType.UploadCustomerPf or _AttachType.UploadSalesExpertPf => "PreFactor",
        _AttachType.DocPayFactor or _AttachType.DocPayPreFactor => "Accountancy",
        _AttachType.ContractAttach => "Contract",
        _AttachType.Chat => "Chat",
        _AttachType.SupplyFactor => "SupplyFactor",
        _AttachType.Payment => "Payment",
        _AttachType.Cash => "Cash",
        _AttachType.requestAmount => "RequestAmount",
        _AttachType.transfer => "Transfer",
        _ => null
    };

    public static _AttachType[] KnownTypes => Enum.GetValues<_AttachType>()
        .Where(type => ParentEntity(type) != null).ToArray();

    public static string[] ParentEntities => KnownTypes.Select(type => ParentEntity(type)!)
        .Distinct(StringComparer.Ordinal).ToArray();

    public static _AttachType[] TypesForParent(string entity) => KnownTypes
        .Where(type => string.Equals(ParentEntity(type), entity, StringComparison.Ordinal)).ToArray();
}
