#nullable enable
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Customers.Entities;
using CRM.Core.Domain.Deals.Entities;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Core.Domain.Factors.Entities;
using CRM.Framework.Domain;

namespace CRM.Infrastructures.Sql.AccessCatalog;

public sealed partial class DocumentAccessService
{
    public Task<IQueryable<T>> ApplyAsync<T>(IQueryable<T> query, string action, CancellationToken ct) where T : BaseEntity =>
        policies.ApplyAsync(query, action, ct);
    public Task<bool> AllowsRowAsync<T>(T row, string action, CancellationToken ct) where T : BaseEntity =>
        policies.AllowsAsync(row, action, ct);
    public Task<bool> CanAsync(string entity, string action, Guid id, CancellationToken ct) =>
        policies.CanAsync(entity, action, id, ct);
    public Task<IQueryable<Customer>> CustomersAsync(IQueryable<Customer> query, string action, CancellationToken ct) => ApplyAsync(query, action, ct);
    public Task<IQueryable<Deal>> DealsAsync(IQueryable<Deal> query, string action, CancellationToken ct) => ApplyAsync(query, action, ct);
    public Task<IQueryable<PreFactor>> PreFactorsAsync(IQueryable<PreFactor> query, string action, CancellationToken ct) => ApplyAsync(query, action, ct);
    public Task<IQueryable<Factor>> FactorsAsync(IQueryable<Factor> query, string action, CancellationToken ct) => ApplyAsync(query, action, ct);
    public Task<bool> CanCustomerAsync(Guid id, string action, CancellationToken ct) => CanAsync(nameof(Customer), action, id, ct);
    public Task<bool> CanDealAsync(Guid id, string action, CancellationToken ct) => CanAsync(nameof(Deal), action, id, ct);
    public Task<bool> AllowsPreFactorAsync(PreFactor row, string action, CancellationToken ct) => AllowsRowAsync(row, action, ct);
    public Task<bool> AllowsFactorAsync(Factor row, string action, CancellationToken ct) => AllowsRowAsync(row, action, ct);
}
