using CRM.Core.ApplicationServices.Abstractions.Identity;
using CRM.Core.Domain.Cashes.Entities;
using CRM.Core.Domain.Cashes.Repositories;

namespace CRM.Core.ApplicationServices.Cashes.Services;

public static class CashAccess
{
    public static bool IsFinancial(ApplicationActor actor) =>
        actor.HasRole("مدیر ارشد", "مدیر مالی", "کارشناس مالی");

    public static async Task<bool> OwnsAsync(ICashRepository repository, ApplicationActor actor, Cash cash, CancellationToken ct)
    {
        if (cash.CashierId is not Guid cashierId) return false;
        var cashier = await repository.GetCashierAsync(cashierId, false, ct);
        return cashier != null && cashier.UserId == Guid.Parse(actor.User.Id);
    }

    public static async Task<bool> CanReadAsync(ICashRepository repository, ApplicationActor actor, Cash cash, CancellationToken ct) =>
        IsFinancial(actor) || await OwnsAsync(repository, actor, cash, ct);
}
