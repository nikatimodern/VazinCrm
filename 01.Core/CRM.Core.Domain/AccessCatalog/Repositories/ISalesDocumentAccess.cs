#nullable enable
using System;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.Factors.Entities;
using CRM.Core.Domain.PreFactors.Entities;

namespace CRM.Core.Domain.AccessCatalog.Repositories;

/// <summary>Shared sales-document rules for database filtering and record capabilities.</summary>
public interface ISalesDocumentAccess
{
    Task<Expression<Func<PreFactor, bool>>> PreFactorFilterAsync(string userId, string action, CancellationToken ct, bool includeView = true);
    Task<Expression<Func<Factor, bool>>> FactorFilterAsync(string userId, string action, CancellationToken ct, bool includeView = true);
    Task<bool> AllowsPreFactorAsync(string userId, PreFactor row, string action, CancellationToken ct);
    Task<bool> AllowsFactorAsync(string userId, Factor row, string action, CancellationToken ct);
}
