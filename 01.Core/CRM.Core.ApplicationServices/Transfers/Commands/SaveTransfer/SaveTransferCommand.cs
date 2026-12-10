using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.Domain.Accountancies.Repositories;
using CRM.Core.Domain.Accountancies.Enum;
using CRM.Core.Domain.Attachments.Enum;
using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.Abstractions.Identity;
using CRM.Core.ApplicationServices.Abstractions.Services;
using CRM.Core.Domain.LogSystems.Entities;
using CRM.Framework;
using CRM.Core.Domain.Transfers.Entities;
using CRM.Core.Domain.Transfers.Enums;
using CRM.Core.Domain.Transfers.Repositories;
using CRM.Core.ApplicationServices.Transfers.Abstractions;

namespace CRM.Core.ApplicationServices.Transfers.Commands.SaveTransfer;
public sealed record SaveTransferCommand(Transfer Model) : ICommand<int>;
public sealed class SaveTransferCommandHandler(ITransferRepository repository, CurrentActor actor, IApplicationAudit audit, IApplicationDates dates, ITransferEffects effects, IDocumentAccess access, IAccountancyRepository bankAccounts) : ICommandHandler<SaveTransferCommand, int>
{
    public async Task<int> HandleAsync(SaveTransferCommand request, CancellationToken ct)
    {
        var user = (await actor.GetAsync(ct)).User;
        var model = request.Model;
        var create = model.Id == Guid.Empty;
        var original = create ? null : await repository.GetAsync(model.Id, false, ct);
        if (!create && original == null)
            return 404;
        var bankId = model.TransferType == TransferTypeEnum.واریز ? model.ToAccountId : model.FromAccountId;
        if (!bankId.HasValue || bankId.Value == Guid.Empty)
            return 400;
        var previousId = original?.TransferType == model.TransferType
            ? (model.TransferType == TransferTypeEnum.واریز ? original.ToAccountId : original.FromAccountId)
            : null;
        if (bankId != previousId)
        {
            var bank = await bankAccounts.GetBankAsync(bankId.Value, false, ct);
            if (bank == null || !bank.Active || bank.BankAccountType != BankAccountTypeEnum.شرکت)
                return 400;
        }
        // The opposite side is free text and must not retain an old selected ID.
        if (model.TransferType == TransferTypeEnum.واریز)
            model.FromAccountId = null;
        else
            model.ToAccountId = null;
        await repository.BeginAsync(ct);
        if (create)
        {
            model.UserCreator = user.FullName;
            model.UserCreatorID = user.Id;
        }
        else
        {
            model.ModifyDate = DateTime.Now;
            model.ModifyDateTxt = dates.PersianNow();
            model.UserModify = user.FullName;
            model.UserModifyID = user.Id;
        }

        model.TransferDateMiladi = dates.ParsePersian(model.TransferDate) ?? DateTime.Now;
        await repository.SaveAsync(model, create, ct);
        await repository.SaveChangesAsync(ct);
        await audit.LogAsync(original ?? model, create ? null : model, create ? LogActionEnum.ثبت : LogActionEnum.ویرایش, user, ct);
        var changes = await access.PrepareAttachmentChangesAsync(model.Id, _AttachType.transfer, model.Attachments, user.FullName, ct, parentCreated: create);
        if (changes == null)
        {
            await repository.RollbackAsync(CancellationToken.None);
            return 403;
        }
        var attachments = effects.SaveAttachments(changes);
        foreach (var attachment in attachments ?? [])
            attachment.EntityId = model.Id;
        repository.SaveAttachments(attachments ?? []);
        await repository.SaveChangesAsync(ct);
        if (!await access.IsWriteAuthorityCurrentAsync(ct))
        {
            await repository.RollbackAsync(CancellationToken.None);
            return 403;
        }
        await repository.CommitAsync(ct);
        return 200;
    }
}
