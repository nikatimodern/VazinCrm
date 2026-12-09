using CRM.Core.Domain.AccessCatalog.Repositories;
using CRM.Core.ApplicationServices.Abstractions.Identity;
using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.Supplies.Dtos;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.Core.Domain.Attachments.Enum;
using CRM.Core.Domain.LogSystems.Entities;
using CRM.Core.Domain.Supplies.Entities;
using CRM.Core.Domain.Supplies.Models;
using CRM.Core.Domain.Supplies.Repositories;
using CRM.Core.Domain.Supplies.Rules;

namespace CRM.Core.ApplicationServices.Supplies.Commands.UpdateSupplyFactor;
public sealed record UpdateSupplyFactorCommand(SupplyFactor Model) : ICommand<SupplyResult>;
public sealed class UpdateSupplyFactorCommandHandler(ISupplyWriteRepository repository, ISupplyInventoryRepository supplyWarehouse, ISupplyIntegrationServices integrations, CurrentActor actor, ISupplyFinancialRepository financial, IDocumentAccess access) : ICommandHandler<UpdateSupplyFactorCommand, SupplyResult>
{
    public async Task<SupplyResult> HandleAsync(UpdateSupplyFactorCommand command, CancellationToken cancellationToken)
    {
        var model = command.Model;
        var current = await actor.FindAsync(cancellationToken);
        if (current == null)
            return SupplyResult.Unauthenticated();
        var user = current.User;
        if (model == null)
            return SupplyResult.Invalid();
        if (SupplyInvoiceAmounts.Validate(model, allowLegacy: true) is { } validationError)
            return SupplyResult.Invalid(validationError);
        await using var financialLock = await financial.LockAsync(model.Id, cancellationToken);
        var mappings = await financial.GetMappingsAsync(model.Id, cancellationToken);
        if (mappings.Any(mapping => mapping.HasPendingExternalId() || !int.TryParse(mapping.ExEntityId, out var id) || id <= 0))
            return SupplyResult.Invalid("این فاکتور تأمین در فرایند انتقال مالی قرار دارد و قابل ویرایش نیست.");
        await using var transaction = await repository.BeginTransactionAsync(false, cancellationToken);
        try
        {
            var date = integrations.GetDateMiladi(model.Date);
            model.DateMiladi = date ?? DateTime.Now;
            model.ModifyDate = DateTime.Now;
            model.ModifyDateTxt = integrations.GetDateTimePersian();
            model.UserModify = user.FullName;
            model.UserModifyID = user.Id;
            var entity = await repository.GetSupplyFactorForUpdateAsync(model.Id, cancellationToken);
            if (entity == null)
                return SupplyResult.Missing("رکوردی یافت نشد!");
            if (mappings.Count > 0 && (date == null || model.SupplierId != entity.SupplierId ||
                model.DateMiladi.Date != entity.DateMiladi.Date || model.SerialNumber != entity.SerialNumber ||
                model.OfficialType != entity.OfficialType || model.IsDeleted != entity.IsDeleted))
                return SupplyResult.Invalid("پس از انتقال مالی، تأمین‌کننده، تاریخ، شماره و نوع فاکتور قابل تغییر نیستند.");
            if (mappings.Count > 0)
            {
                model.Date = entity.Date;
                model.DateMiladi = entity.DateMiladi;
                model.SupplierTxt = entity.SupplierTxt;
            }
            foreach (var existingItem in entity.Items.OrderBy(x => x.Id))
            {
                await repository.LockSupplyItemAsync(existingItem.Id, cancellationToken);
                var allocated = await repository.SumAllocationsAsync(existingItem.Id, null, Guid.Empty, cancellationToken);
                var replacement = model.Items?.FirstOrDefault(x => x.Id == existingItem.Id && !x.IsDeleted);
                if (allocated > 0 && (replacement == null || replacement.WeightCount < allocated))
                    return SupplyResult.Invalid("آیتم دارای تخصیص را نمی‌توان حذف کرد یا مقدار آن را کمتر از مجموع تخصیص‌ها قرار داد.");
                if (allocated > 0 && replacement != null && (replacement.ProductCode != existingItem.ProductCode || replacement.Product != existingItem.Product || replacement.Unit != existingItem.Unit))
                    return SupplyResult.Invalid("برای تغییر محصول یا واحد آیتم، ابتدا تخصیص‌های آن را حذف کنید.");
            }

            await integrations.LogChangeAsync(entity, model, LogActionEnum.ویرایش, user, cancellationToken, ["SupplyFactorOrderHeads", "Items"]);
            repository.ApplyFactorChanges(entity, model);
            entity.SupplyFactorOrderHeads = model.SupplyFactorOrderHeads;
            var incomingItems = model.Items ?? [];
            if (incomingItems.Any(i => i.Id != Guid.Empty && !entity.Items.Any(existing => existing.Id == i.Id)))
                return SupplyResult.Invalid("آیتم ارسالی متعلق به این فاکتور تامین نیست.");
            if (incomingItems.Any(i => !i.IsDeleted && i.WeightCount <= 0))
                return SupplyResult.Invalid("مقدار آیتم تامین باید مثبت باشد.");
            foreach (var existingItem in entity.Items.ToList())
            {
                var replacement = incomingItems.FirstOrDefault(i => i.Id == existingItem.Id && !i.IsDeleted);
                if (replacement == null)
                    existingItem.IsDeleted = true;
                else
                {
                    repository.ApplyItemChanges(existingItem, replacement);
                    existingItem.SupplyFactorId = entity.Id;
                }
            }

            foreach (var added in incomingItems.Where(i => i.Id == Guid.Empty && !i.IsDeleted))
            {
                added.SupplyFactorId = entity.Id;
                entity.Items.Add(added);
            }

            await repository.SaveChangesAsync(cancellationToken);
            var changes = await access.PrepareAttachmentChangesAsync(model.Id, _AttachType.SupplyFactor, model.Attachments, user.FullName, cancellationToken);
            if (changes == null) return SupplyResult.Denied();
            var attach = integrations.SaveAttachments(changes, _AttachType.SupplyFactor, false);
            foreach (var att in attach.Where(f => f.EntityId == null))
            {
                att.EntityId = model.Id;
            }

            repository.UpdateAttachments(attach);
            await repository.SaveChangesAsync(cancellationToken);
            foreach (var supplyItem in entity.Items.OrderBy(i => i.Id))
                await supplyWarehouse.SynchronizeAsync(supplyItem, user, cancellationToken);
            if (!await access.IsWriteAuthorityCurrentAsync(cancellationToken)) return SupplyResult.Denied();
            await transaction.CommitAsync(cancellationToken);
            return SupplyResult.Success();
        }
        catch (Exception e)when (!cancellationToken.IsCancellationRequested)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            return SupplyResult.Invalid(e is InvalidOperationException ? e.Message : "ویرایش فاکتور تامین انجام نشد.");
        }
    }
}
