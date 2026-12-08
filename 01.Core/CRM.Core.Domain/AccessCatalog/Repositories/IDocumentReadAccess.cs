#nullable enable
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Factors.Entities;

namespace CRM.Core.Domain.AccessCatalog.Repositories;

/// <summary>Request-local document access; apply before materializing lists, totals and exports.</summary>
public interface IDocumentReadAccess
{
    Task<IQueryable<T>> ApplyAsync<T>(IQueryable<T> query, string action, CancellationToken ct) where T : CRM.Framework.Domain.BaseEntity;
    // Contextual read only: registered child links to an authorized pre-factor.
    // Unknown links and implementations that have not opted in deny access.
    Task<IQueryable<T>> ApplyPreFactorRelatedViewAsync<T>(IQueryable<T> query, CancellationToken ct)
        where T : CRM.Framework.Domain.BaseEntity => Task.FromResult(query.Where(row => false));
    Task<bool> HasAsync(string entity, string action, CancellationToken ct);
    // Capability selects relevant workflow history; exact record policies still authorize every pending row.
    Task<bool> HasCapabilityAsync(string entity, string action, CancellationToken ct) => Task.FromResult(false);
    bool IsEnforced(string entity);
    Task<bool> CanChangePreFactorExpertAsync(System.Guid id, string action, CancellationToken ct);
    Task<IQueryable<Accountancy>> ReceivedChecksAsync(IQueryable<Accountancy> query, CancellationToken ct);
    Task<IQueryable<PreFactor>> PreFactorsAsync(IQueryable<PreFactor> query, string action, CancellationToken ct);
    Task<IQueryable<Factor>> FactorsAsync(IQueryable<Factor> query, string action, CancellationToken ct);
}
