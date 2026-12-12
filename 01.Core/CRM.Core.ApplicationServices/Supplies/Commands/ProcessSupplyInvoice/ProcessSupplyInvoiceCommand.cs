using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.Abstractions.Identity;
using CRM.Core.ApplicationServices.Supplies.Dtos;
using CRM.Core.Domain.Attachments.Entities;
using CRM.Core.Domain.Supplies.Models;
using CRM.Core.Domain.Supplies.Repositories;

namespace CRM.Core.ApplicationServices.Supplies.Commands.ProcessSupplyInvoice;
public sealed record ProcessSupplyInvoiceCommand(Attachment Attachment) : ICommand<SupplyResult>;

public sealed class ProcessSupplyInvoiceCommandHandler(
    ISupplyQueryRepository repository,
    ISupplyIntegrationServices integrations,
    CurrentActor actor) : ICommandHandler<ProcessSupplyInvoiceCommand, SupplyResult>
{
    public async Task<SupplyResult> HandleAsync(ProcessSupplyInvoiceCommand command, CancellationToken cancellationToken)
    {
        var current = await actor.FindAsync(cancellationToken);
        if (current == null || current.HasRole("مشتری") ||
            !current.HasRole("مدیر تامین", "کارشناس تامین", "مدیر ارشد", "مدیر اجرایی", "مدیر عامل", "مدیر مالی", "کارشناس مالی"))
            return SupplyResult.Unauthenticated();

        var attachment = command.Attachment;
        if (attachment == null || attachment.IsDeleted)
            return SupplyResult.Invalid("فایل فاکتور ارسال نشده است.");

        if (attachment.Id != Guid.Empty)
        {
            if (attachment.EntityId is not Guid factorId || factorId == Guid.Empty)
                return SupplyResult.Invalid("شناسه فاکتور تامین نامعتبر است.");

            var storedAttachment = await repository.GetSupplyFactorAttachmentAsync(factorId, attachment.Id, cancellationToken);
            if (storedAttachment == null)
                return SupplyResult.Missing("پیوست فاکتور تامین یافت نشد.");

            attachment = storedAttachment;
        }
        else if (attachment.File == null || attachment.File.Length == 0)
        {
            return SupplyResult.Invalid("فایل فاکتور ارسال نشده است.");
        }

        return await integrations.ProcessInvoiceAsync(attachment, cancellationToken);
    }
}
