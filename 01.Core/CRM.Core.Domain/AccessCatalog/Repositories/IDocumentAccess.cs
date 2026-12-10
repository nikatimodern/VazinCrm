#nullable enable
using System;
using CRM.Core.Domain.Attachments.Enum;
using CRM.Core.Domain.Attachments.Entities;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AccessCatalog.Entities;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Customers.Entities;
using CRM.Core.Domain.Deals.Entities;
using CRM.Core.Domain.Factors.Entities;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Framework.Domain;

namespace CRM.Core.Domain.AccessCatalog.Repositories;

/// <summary>Shared document capabilities used by endpoints, application services and rendering.</summary>
public interface IDocumentAccess : IDocumentReadAccess
{
    Task<bool> CanReadDescriptionDefaultsAsync(string entity, Guid? documentId, CancellationToken ct);
    Task<bool> CanSubmitPreFactorAccountanciesAsync(Guid preFactorId, CancellationToken ct);
    Task<bool> CanTaxationRecordAsync(string kind, Guid id, CancellationToken ct);
    Task<bool> OwnsAttachmentsAsync(Guid parentId, IEnumerable<Guid> attachmentIds, CancellationToken ct, _AttachType? type = null);
    Task<bool> CanCreateAttachmentAsync(Attachment proposal, bool parentCreated, CancellationToken ct) => CanCreateAsync(proposal, ct);
    Task<bool> CanReadAttachmentPathAsync(string path, CancellationToken ct);
    // Canonical changed records only; null means invalid input or denied mutation.
    Task<IList<Attachment>?> PrepareAttachmentChangesAsync(Guid parentId, _AttachType type,
        IEnumerable<Attachment>? submitted, string actorName, CancellationToken ct, bool parentCreated = false) =>
        Task.FromResult<IList<Attachment>?>(null);
    Task<IQueryable<Customer>> CustomersAsync(IQueryable<Customer> query, string action, CancellationToken ct);
    Task<IQueryable<Deal>> DealsAsync(IQueryable<Deal> query, string action, CancellationToken ct);
    Task<bool> CanCustomerAsync(Guid id, string action, CancellationToken ct);
    Task<bool> CanDealAsync(Guid id, string action, CancellationToken ct);
    Task<DealDocumentCreationAccess?> GetRelatedDocumentCreationAsync(Guid id, CancellationToken ct) =>
        Task.FromResult<DealDocumentCreationAccess?>(null);
    Task<bool> CanChatAsync(Guid id, CancellationToken ct);
    Task<bool> CanNotifyAssignedSupplyExpertAsync(Guid preFactorId, string recipientId, CancellationToken ct) => Task.FromResult(false);
    Task<bool> HasAnyAsync(string entity, string action, CancellationToken ct);
     Task<bool> CanUseMappingWorkspaceAsync(CancellationToken ct);
    Task<bool> HasDashboardSourceViewAsync(string entity, CancellationToken ct);
    Task<IQueryable<T>> ApplyDashboardOwnersAsync<T>(IQueryable<T> query, string action, string ownerProperty, CancellationToken ct) where T : class;
    Task<bool> IsExternalCustomerAsync(CancellationToken ct);
    Task<bool> AllowsPreFactorAsync(PreFactor row, string action, CancellationToken ct);
    Task<bool> AllowsFactorAsync(Factor row, string action, CancellationToken ct);
    Task<bool> CanWarehouseScopeAsync(string entity, string action, Guid warehouseId, CancellationToken ct);
    Task<bool> CanCreateAsync<T>(T proposed, CancellationToken ct) where T : BaseEntity => Task.FromResult(false);
    Task<bool> CanAccessProposedAsync<T>(T proposed, string action, CancellationToken ct) where T : BaseEntity => Task.FromResult(false);
    Task<bool> AllowsRowAsync<T>(T row, string action, CancellationToken ct) where T : BaseEntity;
    Task<IReadOnlySet<Guid>> AllowedIdsAsync(string entity, string action, IEnumerable<Guid> ids, CancellationToken ct);
    Task<IReadOnlySet<Guid>> AllowedMaterializedIdsAsync<T>(IReadOnlyList<T> rows, string action, CancellationToken ct) where T : BaseEntity;
    Task<IReadOnlySet<string>> AllowedRecipientsAsync(IEnumerable<string> candidates, IReadOnlyList<RecordAccessTarget> sources, CancellationToken ct);
    Task<IReadOnlySet<(string UserId, Guid RecordId)>> AllowedRecipientRecordsAsync(string entity,
        IEnumerable<(string UserId, Guid RecordId)> candidates, CancellationToken ct);
    Task<bool> CanRecipientViewProposedAsync<T>(string userId, T row, CancellationToken ct) where T : BaseEntity;
    Task<bool> IsWriteAuthorityCurrentAsync(CancellationToken ct);
    Task<bool> CanAsync(string entity, string action, Guid id, CancellationToken ct);
    Task<bool> CanOpenPreFactorExpertEditorAsync(CancellationToken ct);
    Task<bool> CanReassignPreFactorExpertsAsync(Guid id, CancellationToken ct);
    Task<bool> CanExportExcelAsync(string entity, CancellationToken ct);
    Task<bool> CanOpenDepositFinancialAsync(CancellationToken ct);
    Task<bool> CanViewExternalInvoicesAsync(CancellationToken ct);
    Task<bool> CanExportDepositAsync(Guid id, CancellationToken ct);
    Task<CartableAccessState> GetCartableAccessAsync(CancellationToken ct);
    Task<bool> HasViewAsync(string entity, CancellationToken ct);
    Task<IQueryable<PreFactor>> ApplyOrderCreationPreFactorsAsync(IQueryable<PreFactor> rows, CancellationToken ct) =>
        Task.FromResult(rows.Where(row => false));
    Task<IReadOnlySet<Guid>> OrderCreatablePreFactorIdsAsync(IEnumerable<Guid> ids, CancellationToken ct) =>
        Task.FromResult<IReadOnlySet<Guid>>(new HashSet<Guid>());
    Task<bool> CanViewAccountancyPaymentTypeAsync(CRM.Core.Domain.Accountancies.Enum.PayTypeEnum payType, CancellationToken ct) => Task.FromResult(false);
}
public sealed record DealDocumentCreationAccess(bool CanCreatePreFactor, bool CanCreateReport);
