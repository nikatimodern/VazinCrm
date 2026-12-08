#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.Deals.Enums;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.PreFactors.Repositories;
using CRM.Core.Domain.PreFactors.Rules;
using CRM.EndPoint.FrontEnd.Models.PreFactors;
using CRM.EndPoint.FrontEnd.Security;

namespace CRM.EndPoint.FrontEnd.Services;

/// <summary>Prepares already-loaded card data and batches presentation access checks.
/// Uses batched read projections; does not mutate entities or authorize writes.</summary>
public sealed class PreFactorCardDataService(DocumentAccessPolicy access, IPreFactorCardReadRepository detailsRepository)
{
    public async Task<PreFactorCardBatch> PrepareAsync(
        IReadOnlyList<PreFactor> source,
        IReadOnlyList<string> actions,
        IReadOnlyList<string> openDealActions,
        CancellationToken ct,
        bool loadDetails = false,
        bool includeExternal = false)
    {
        var visible = await access.AllowedMaterializedIdsAsync(source, "View", ct);
        var rows = source.Where(row => visible.Contains(row.Id)).ToArray();
        IReadOnlyDictionary<Guid, PreFactorCardDetails> details = new Dictionary<Guid, PreFactorCardDetails>();
        if (loadDetails)
        {
            var activeIds = rows.Where(row => !row.IsDeleted).Select(row => row.Id).ToArray();
            var deletedIds = rows.Where(row => row.IsDeleted).Select(row => row.Id).ToArray();
            var loaded = (await detailsRepository.GetAsync(activeIds, includeExternal, ct))
                .ToDictionary(pair => pair.Key, pair => pair.Value);
            if (deletedIds.Length > 0)
                foreach (var pair in await detailsRepository.GetAsync(deletedIds, includeExternal, ct, includeDeleted: true))
                    loaded[pair.Key] = pair.Value;
            details = loaded;
            rows = rows.Where(row => details.ContainsKey(row.Id)).ToArray();
        }
        var permittedActions = new Dictionary<string, IReadOnlySet<Guid>>(StringComparer.Ordinal);

        // Existing shared-card restrictions are supplied by the caller during the compatibility phase.
        foreach (var action in actions.Distinct(StringComparer.Ordinal))
        {
            var candidates = loadDetails ? WorkflowCandidates(rows, action) : rows;
            permittedActions[action] = candidates.Length == 0 ? new HashSet<Guid>()
                : await access.AllowedMaterializedIdsAsync(candidates, action, ct);
        }

        if (openDealActions.Count > 0)
        {
            var open = rows.Where(row => !IsDealClosed(row, details.GetValueOrDefault(row.Id))).ToArray();
            foreach (var action in openDealActions.Distinct(StringComparer.Ordinal))
            {
                var candidates = loadDetails ? WorkflowCandidates(open, action) : open;
                permittedActions[action] = candidates.Length == 0 ? new HashSet<Guid>()
                    : await access.AllowedMaterializedIdsAsync(candidates, action, ct);
            }
        }

        IReadOnlySet<Guid> customers = rows.Length == 0
            ? new HashSet<Guid>()
            : await access.AllowedIdsAsync("Customer", "View",
                rows.Where(row => row.CustomerId.HasValue)
                    .Select(row => row.CustomerId!.Value).Distinct(), ct);

        var cards = new Dictionary<Guid, PreFactorCardViewModel>(rows.Length);
        foreach (var row in rows)
        {
            ct.ThrowIfCancellationRequested();
            var cardDetails = details.GetValueOrDefault(row.Id);
            cards.TryAdd(row.Id, CreateCard(row, cardDetails) with { Details = cardDetails });
        }

        return new PreFactorCardBatch(rows, cards, permittedActions, customers);
    }

    private static PreFactor[] WorkflowCandidates(PreFactor[] rows, string action) => action switch
    {
        "AssignTamin" => rows.Where(row => PreFactorWorkflowRules.CanPerform(row, action) ||
            PreFactorWorkflowRules.CanPerform(row, "ResendTamin")).ToArray(),
        "ApproveTamin" or "RejectTamin" or "ApproveSales" or "RejectSales" or
        "ApproveFinancial" or "RejectFinancial" or "EditSalesAmount" or "Close" or
        "Complete" or "UndoComplete" or "RestoreInvalid" or "SendToCustomer" or
        "ApproveCustomerManual" => rows.Where(row => PreFactorWorkflowRules.CanPerform(row, action)).ToArray(),
        _ => rows
    };

    private static bool IsDealClosed(PreFactor row, PreFactorCardDetails? details) =>
        details?.DealFinanciallyApproved ?? (row.Deal?.FinancialStatus == DealFinancialStausEnum.تایید_شده);

    private static PreFactorCardViewModel CreateCard(PreFactor row, PreFactorCardDetails? details) => new(
        row.Id,
        row.SerialNumber,
        row.DealSerialNumber,
        row.Date,
        row.ValidityDade,
        row.AcceptedDateTxt,
        row.Accepted,
        row.CustomerId,
        row.CustomerEntity?.CustomerCode.ToString(),
        row.CustomerCode?.ToString(),
        row.Customer,
        row.AgentName,
        row.UserCreator,
        row.UserTaminTxt,
        row.Pftype,
        row.PrePftype,
        row.PftypeTxt,
        row.HasReturned,
        row.ReturnFromPftype,
        row.IsDeleted,
        IsDealClosed(row, details),
        row.CurrencyTypeTxt ?? "ريال",
        new PreFactorCardSourceAmounts(
            row.SumTotalAmount, row.TotalTax, row.Discount, row.SumTotalAmountTax,
            row.PaymentAmount, row.ReciveAmount));
}
