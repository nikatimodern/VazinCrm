using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.ApplicationServices.Cashes.Abstractions;
using CRM.Core.Domain.Cashes.Entities;
using CRM.Core.Domain.Attachments.Entities;
using CRM.Core.Domain.Attachments.Enum;
using CRM.EndPoint.FrontEnd.Services.SepidarServices;

using static CRM.Core.Domain.ExternalSoftwares.ExternalSoftwareIds;

namespace CRM.EndPoint.FrontEnd.Services.Cashes;
public sealed class CashEffects(FileSaver files, Sepidar1Service first, Sepidar2Service second, SepidarUserResolver sepidarUsers) : ICashEffects
{
    public int ParseNumber(string value) => TextService.convertToInt(value ?? "");
    public string Normalize(string value) => TextService.NormalizePersianText(value);
    public IList<Attachment> SaveAttachments(IList<Attachment> attachments) => files.SaveAttachments(attachments, _AttachType.Cash, removeFile: false);

    public async Task<(string EntityName, string EntityId)?> SendAsync(Guid id, Cash cash, string tafsiliCode, int centerId, string cashCode, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        SepidarService service = id == Sepidar1SoftwareId ? first : id == Sepidar2SoftwareId ? second : throw new InvalidOperationException("Invalid external software.");
        var creator = await sepidarUsers.GetCurrentExternalUserIdAsync(id, service, ct);
        return await service.SendCashToSepidar(cash, tafsiliCode, centerId, cashCode, creator, ct);
    }
}
