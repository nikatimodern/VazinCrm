#nullable enable
using System;
using CRM.Core.Domain.Attachments.Enum;
using CRM.Core.Domain.Attachments.Entities;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.AccessCatalog.Policies;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Customers.Entities;
using CRM.Core.Domain.Deals.Entities;
using CRM.Core.Domain.Factors.Entities;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Framework.Domain;

namespace CRM.EndPoint.FrontEnd.Security;

/// <summary>Compatibility adapter for existing Razor and MVC callers. Access rules live in Infrastructure.</summary>
public sealed class DocumentAccessPolicy(IDocumentAccess access) : IDocumentAccess
{
    public Task<bool> CanReadDescriptionDefaultsAsync(string entity, Guid? documentId, CancellationToken ct) =>
        access.CanReadDescriptionDefaultsAsync(entity, documentId, ct);

    public Task<bool> CanSubmitPreFactorAccountanciesAsync(Guid preFactorId, CancellationToken ct) =>
        access.CanSubmitPreFactorAccountanciesAsync(preFactorId, ct);

    public Task<bool> CanTaxationRecordAsync(string kind, Guid id, CancellationToken ct) =>
        access.CanTaxationRecordAsync(kind, id, ct);

    public Task<bool> OwnsAttachmentsAsync(Guid parentId, IEnumerable<Guid> attachmentIds, CancellationToken ct, _AttachType? type = null) =>
        access.OwnsAttachmentsAsync(parentId, attachmentIds, ct, type);

    public Task<bool> CanCreateAttachmentAsync(Attachment proposal, bool parentCreated, CancellationToken ct) =>
        access.CanCreateAttachmentAsync(proposal, parentCreated, ct);

    public Task<bool> CanReadAttachmentPathAsync(string path, CancellationToken ct) =>
        access.CanReadAttachmentPathAsync(path, ct);

    public Task<IList<Attachment>?> PrepareAttachmentChangesAsync(Guid parentId, _AttachType type,
        IEnumerable<Attachment>? submitted, string actorName, CancellationToken ct, bool parentCreated = false) =>
        access.PrepareAttachmentChangesAsync(parentId, type, submitted, actorName, ct, parentCreated);

    public bool IsEnforced(string entity) =>
        access.IsEnforced(entity);

    public Task<IQueryable<Customer>> CustomersAsync(IQueryable<Customer> query, string action, CancellationToken ct) =>
        access.CustomersAsync(query, action, ct);

    public Task<IQueryable<Deal>> DealsAsync(IQueryable<Deal> query, string action, CancellationToken ct) =>
        access.DealsAsync(query, action, ct);

    public Task<bool> CanCustomerAsync(Guid id, string action, CancellationToken ct) =>
        access.CanCustomerAsync(id, action, ct);

    public Task<bool> CanDealAsync(Guid id, string action, CancellationToken ct) =>
        access.CanDealAsync(id, action, ct);

    public Task<bool> CanChatAsync(Guid id, CancellationToken ct) =>
        access.CanChatAsync(id, ct);

    public Task<bool> HasAsync(string entity, string action, CancellationToken ct) =>
        access.HasAsync(entity, action, ct);

    public Task<bool> HasCapabilityAsync(string entity, string action, CancellationToken ct) =>
        access.HasCapabilityAsync(entity, action, ct);

    public Task<bool> HasAnyAsync(string entity, string action, CancellationToken ct) =>
        access.HasAnyAsync(entity, action, ct);

    public Task<bool> CanUseMappingWorkspaceAsync(CancellationToken ct) =>
        access.CanUseMappingWorkspaceAsync(ct);

    public Task<bool> HasDashboardSourceViewAsync(string entity, CancellationToken ct) =>
        access.HasDashboardSourceViewAsync(entity, ct);

    public Task<IQueryable<T>> ApplyDashboardOwnersAsync<T>(IQueryable<T> query, string action, string ownerProperty, CancellationToken ct) where T : class =>
        access.ApplyDashboardOwnersAsync<T>(query, action, ownerProperty, ct);

    public Task<bool> IsExternalCustomerAsync(CancellationToken ct) =>
        access.IsExternalCustomerAsync(ct);

    public Task<IQueryable<PreFactor>> PreFactorsAsync(IQueryable<PreFactor> query, string action, CancellationToken ct) =>
        access.PreFactorsAsync(query, action, ct);

    public Task<IQueryable<Factor>> FactorsAsync(IQueryable<Factor> query, string action, CancellationToken ct) =>
        access.FactorsAsync(query, action, ct);

    public Task<bool> AllowsPreFactorAsync(PreFactor row, string action, CancellationToken ct) =>
        access.AllowsPreFactorAsync(row, action, ct);

    public Task<bool> AllowsFactorAsync(Factor row, string action, CancellationToken ct) =>
        access.AllowsFactorAsync(row, action, ct);

    public Task<IQueryable<Accountancy>> ReceivedChecksAsync(IQueryable<Accountancy> query, CancellationToken ct) =>
        access.ReceivedChecksAsync(query, ct);

    public Task<bool> CanWarehouseScopeAsync(string entity, string action, Guid warehouseId, CancellationToken ct) =>
        access.CanWarehouseScopeAsync(entity, action, warehouseId, ct);

    public Task<IQueryable<T>> ApplyAsync<T>(IQueryable<T> query, string action, CancellationToken ct) where T : BaseEntity =>
        access.ApplyAsync<T>(query, action, ct);

    public Task<IQueryable<T>> ApplyPreFactorRelatedViewAsync<T>(IQueryable<T> query, CancellationToken ct) where T : BaseEntity =>
        access.ApplyPreFactorRelatedViewAsync(query, ct);

    public Task<IReadOnlySet<(string UserId, Guid RecordId)>> AllowedRecipientRecordsAsync(string entity,
        IEnumerable<(string UserId, Guid RecordId)> candidates, CancellationToken ct) =>
        access.AllowedRecipientRecordsAsync(entity, candidates, ct);

    public Task<bool> CanRecipientViewProposedAsync<T>(string userId, T row, CancellationToken ct) where T : BaseEntity =>
        access.CanRecipientViewProposedAsync(userId, row, ct);

    public Task<bool> CanCreateAsync<T>(T proposed, CancellationToken ct) where T : BaseEntity =>
        access.CanCreateAsync(proposed, ct);

    public Task<bool> CanAccessProposedAsync<T>(T proposed, string action, CancellationToken ct) where T : BaseEntity =>
        access.CanAccessProposedAsync(proposed, action, ct);

    public Task<bool> AllowsRowAsync<T>(T row, string action, CancellationToken ct) where T : BaseEntity =>
        access.AllowsRowAsync<T>(row, action, ct);

    public Task<IReadOnlySet<Guid>> AllowedIdsAsync(string entity, string action, IEnumerable<Guid> ids, CancellationToken ct) =>
        access.AllowedIdsAsync(entity, action, ids, ct);
    public Task<IReadOnlySet<Guid>> AllowedMaterializedIdsAsync<T>(IReadOnlyList<T> rows, string action, CancellationToken ct) where T : BaseEntity =>
        access.AllowedMaterializedIdsAsync(rows, action, ct);
    public Task<IReadOnlySet<string>> AllowedRecipientsAsync(IEnumerable<string> candidates, IReadOnlyList<RecordAccessTarget> sources, CancellationToken ct) =>
        access.AllowedRecipientsAsync(candidates, sources, ct);

    public Task<bool> IsWriteAuthorityCurrentAsync(CancellationToken ct) => access.IsWriteAuthorityCurrentAsync(ct);

    public Task<bool> CanAsync(string entity, string action, Guid id, CancellationToken ct) =>
        access.CanAsync(entity, action, id, ct);

    public Task<bool> CanChangePreFactorExpertAsync(Guid id, string action, CancellationToken ct) =>
        access.CanChangePreFactorExpertAsync(id, action, ct);

    public Task<bool> CanOpenPreFactorExpertEditorAsync(CancellationToken ct) =>
        access.CanOpenPreFactorExpertEditorAsync(ct);

    public Task<bool> CanReassignPreFactorExpertsAsync(Guid id, CancellationToken ct) =>
        access.CanReassignPreFactorExpertsAsync(id, ct);

    public Task<bool> CanExportExcelAsync(string entity, CancellationToken ct) =>
        access.CanExportExcelAsync(entity, ct);

    public Task<bool> CanOpenDepositFinancialAsync(CancellationToken ct) =>
        access.CanOpenDepositFinancialAsync(ct);

    public Task<bool> CanViewExternalInvoicesAsync(CancellationToken ct) =>
        access.CanViewExternalInvoicesAsync(ct);

    public Task<bool> CanExportDepositAsync(Guid id, CancellationToken ct) =>
        access.CanExportDepositAsync(id, ct);

    public Task<CartableAccessState> GetCartableAccessAsync(CancellationToken ct) =>
        access.GetCartableAccessAsync(ct);

    public Task<IQueryable<PreFactor>> ApplyOrderCreationPreFactorsAsync(IQueryable<PreFactor> rows, CancellationToken ct) =>
        access.ApplyOrderCreationPreFactorsAsync(rows, ct);

    public Task<IReadOnlySet<Guid>> OrderCreatablePreFactorIdsAsync(IEnumerable<Guid> ids, CancellationToken ct) =>
        access.OrderCreatablePreFactorIdsAsync(ids, ct);

    public async Task<bool> HasAttachmentCapabilityAsync(_AttachType type, string action, CancellationToken ct)
    {
        if (AttachmentAccessRules.ParentEntity(type) is not string parent || !AttachmentAccessRules.IsOperation(action)) return false;
        if (!AttachmentAccessRules.HasIndependentPermission(type))
        {
            var parentAction = AttachmentAccessRules.ParentOperation(type, action);
            return parentAction == "View" ? await access.HasViewAsync(parent, ct) : await access.HasCapabilityAsync(parent, parentAction, ct);
        }

        if (!await access.HasViewAsync(parent, ct) ||
            !await access.HasAnyAsync("Attachment", AttachmentAccessRules.Permission("View", type), ct)) return false;
        return action == "View" || await access.HasCapabilityAsync("Attachment", AttachmentAccessRules.Permission(action, type), ct);
    }

    public Task<bool> HasViewAsync(string entity, CancellationToken ct) =>
        access.HasViewAsync(entity, ct);
    public Task<bool> CanViewAccountancyPaymentTypeAsync(CRM.Core.Domain.Accountancies.Enum.PayTypeEnum payType, CancellationToken ct) =>
        access.CanViewAccountancyPaymentTypeAsync(payType, ct);

}
