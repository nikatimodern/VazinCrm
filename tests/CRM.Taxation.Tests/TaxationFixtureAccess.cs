using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Factors.Entities;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Framework.Domain;

namespace CRM.Taxation.Tests;

// Existing protocol fixtures own their disposable data and do not model CRM authorization.
internal sealed class TaxationFixtureAccess : IDocumentReadAccess
{
    public static TaxationFixtureAccess Instance { get; } = new();
    public bool IsEnforced(string entity) => true;
    public Task<bool> HasAsync(string entity, string action, CancellationToken ct) => Task.FromResult(true);
    public Task<bool> CanChangePreFactorExpertAsync(Guid id, string action, CancellationToken ct) => Task.FromResult(true);
    public Task<IQueryable<T>> ApplyAsync<T>(IQueryable<T> query, string action, CancellationToken ct) where T : BaseEntity => Task.FromResult(query);
    public Task<IQueryable<Accountancy>> ReceivedChecksAsync(IQueryable<Accountancy> query, CancellationToken ct) => Task.FromResult(query);
    public Task<IQueryable<PreFactor>> PreFactorsAsync(IQueryable<PreFactor> query, string action, CancellationToken ct) => Task.FromResult(query);
    public Task<IQueryable<Factor>> FactorsAsync(IQueryable<Factor> query, string action, CancellationToken ct) => Task.FromResult(query);
}
