using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.Abstractions.Identity;
using CRM.Core.ApplicationServices.Abstractions.Services;
using CRM.Core.ApplicationServices.Accountancies.Dtos;
using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Accountancies.Enum;
using CRM.Core.Domain.Accountancies.Repositories;
using CRM.Core.Domain.LogSystems.Entities;

namespace CRM.Core.ApplicationServices.Accountancies.Commands.ChangeStatusAllAcc;

public sealed record ChangeStatusAllAccCommand(Guid[] Ids) : ICommand<AccountancyOutcome>;

public sealed class ChangeStatusAllAccCommandHandler(IAccountancyRepository repository, CurrentActor actor,
    IApplicationAudit audit, IDepositFinancialRepository financial, IDocumentAccess access)
    : ICommandHandler<ChangeStatusAllAccCommand, AccountancyOutcome>
{
    public async Task<AccountancyOutcome> HandleAsync(ChangeStatusAllAccCommand request, CancellationToken ct)
    {
        if (request.Ids is not { Length: > 0 } || request.Ids.Any(id => id == Guid.Empty))
            return new(400);
        var ids = request.Ids.Distinct().Order().ToArray();
        var user = (await actor.GetAsync(ct)).User;
        if (!user.IsEmployee && user.IsCustomer) return new(403);
        if ((await access.AllowedIdsAsync("Accountancy", "SendToFinancial", ids, ct)).Count != ids.Length)
            return new(403);

        var locks = new List<IAsyncDisposable>();
        try
        {
            foreach (var id in ids)
                locks.Add(await financial.LockAsync(id, ct));

            // Re-evaluate the exact same record policy after acquiring the write locks.
            if ((await access.AllowedIdsAsync("Accountancy", "SendToFinancial", ids, ct)).Count != ids.Length)
                return new(403);

            var pending = new List<(Accountancy Current, Accountancy Original)>();
            foreach (var id in ids)
            {
                var original = await repository.GetAsync(id, false, false, ct);
                if (original == null) return new(404, "رکوردی یافت نشد!");
                if (original.Status is not (AccStatusEnum.ثبت_اولیه or AccStatusEnum.رد_شده))
                    return new(409, "وضعیت صورتحساب تغییر کرده است.");
                if (original.GetChequeModificationRestriction() is { } restriction)
                    return new(409, restriction);
                var current = await repository.GetAsync(id, false, true, ct);
                if (current == null) return new(404, "رکوردی یافت نشد!");
                pending.Add((current, original));
            }

            if (!await access.IsWriteAuthorityCurrentAsync(ct)) return new(403);
            foreach (var (current, original) in pending)
            {
                current.Status = AccStatusEnum.در_دست_تایید;
                await audit.LogAsync(original, current, LogActionEnum.تغییر_وضعیت, user, ct, null, "ارسال به مالی");
            }
            await repository.SaveAsync(ct);
            return new(200);
        }
        finally
        {
            for (var index = locks.Count - 1; index >= 0; index--)
                await locks[index].DisposeAsync();
        }
    }
}
