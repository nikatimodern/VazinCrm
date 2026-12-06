using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.Abstractions.Identity;
using CRM.Core.ApplicationServices.Abstractions.Services;
using CRM.Core.Domain.LogSystems.Entities;
using CRM.Framework;
using CRM.Core.Domain.Cashes.Entities;
using CRM.Core.Domain.Cashes.Enums;
using CRM.Core.Domain.Cashes.Repositories;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Accountancies.Enum;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.Core.Domain.Attachments.Entities;
using CRM.Core.Domain.ExternalSoftwares.Entites;
using CRM.Core.Domain.ExternalSoftwares.Enums;
using CRM.Core.Domain.Querying;
using CRM.Core.ApplicationServices.Cashes.Abstractions;
using CRM.Core.ApplicationServices.Cashes.Dtos;
using CRM.Core.ApplicationServices.Cashes.Services;

namespace CRM.Core.ApplicationServices.Cashes.Queries.GetCashierBalance;
public sealed record GetCashierBalanceQuery(Guid? CashierId = null) : IQuery<List<CashierBalanceDto>>;
public sealed class GetCashierBalanceQueryHandler(ICashRepository repository, CurrentActor actor) : IQueryHandler<GetCashierBalanceQuery, List<CashierBalanceDto>>
{
    public async Task<List<CashierBalanceDto>> HandleAsync(GetCashierBalanceQuery request, CancellationToken ct)
    {
        var current = await actor.GetAsync(ct);
        var userId = Guid.Parse(current.User.Id);
        if (request.CashierId is Guid id)
        {
            var cashier = await repository.GetCashierAsync(id, false, ct);
            if (cashier == null || (!CashAccess.IsFinancial(current) && cashier.UserId != userId)) return [];
            var balance = await repository.GetBalanceAsync(id, ct);
            return balance == null ? [] : [balance];
        }

        if (!current.HasRole("تنخواه دار")) return [];
        var balances = await repository.GetBalancesAsync(userId, ct);
        if (balances.Count > 1)
        {
            balances.Insert(0, new CashierBalanceDto
            {
                CashierId = Guid.Empty,
                Title = "مجموع تنخواه‌ها",
                TotalCredit = balances.Sum(x => x.TotalCredit),
                ApprovedDebit = balances.Sum(x => x.ApprovedDebit),
                PendingDebit = balances.Sum(x => x.PendingDebit)
            });
        }
        return balances;
    }
}
