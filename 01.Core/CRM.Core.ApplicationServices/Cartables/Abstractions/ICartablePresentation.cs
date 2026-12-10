using CRM.Core.Domain.Cartables.Repositories;
using CRM.Core.ApplicationServices.Cartables.Queries.GetCartableFactors;

namespace CRM.Core.ApplicationServices.Cartables.Abstractions;
public interface ICartablePresentation
{
    Task<object> PreFactorsAsync(CartablePreFactors data, bool standaloneCards, CancellationToken ct);
    Task<object> FactorsAsync(CartableFactorData data, int passType, CancellationToken ct);
}
