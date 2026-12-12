using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.ApplicationServices.Supplies.Dtos;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.Core.Domain.Attachments.Entities;
using CRM.Core.Domain.Attachments.Enum;
using CRM.Core.Domain.LogSystems.Entities;
using CRM.Core.Domain.Supplies.Models;
using CRM.EndPoint.FrontEnd.Services.AI;
using CRM.EndPoint.FrontEnd.Services.LogSystem;

namespace CRM.EndPoint.FrontEnd.Services;
public sealed class SupplyIntegrationServices(DateTimeServices dates, FileSaver files, LogSystemService audit, AiService ai) : ISupplyIntegrationServices
{
    public DateTime? GetDateMiladi(string value) => dates.GetDateMiladi(value);
    public string GetDateTimePersian() => dates.GetDateTimePersian();
    public IList<Attachment> SaveAttachments(IList<Attachment> attachments, _AttachType type, bool removeFile = true) => files.SaveAttachments(attachments, type, null, removeFile);
    public async Task LogChangeAsync<T>(T original, T updated, LogActionEnum action, AppUser user, CancellationToken cancellationToken, List<string> collections = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await audit.LogChange(original, updated, action, user, collections);
    }

    public async Task<SupplyResult> ProcessInvoiceAsync(Attachment attachment, CancellationToken cancellationToken)
    {
        if (attachment.Id != Guid.Empty)
        {
            if (!IsSupplyFactorFilePath(attachment.Url))
                return SupplyResult.Invalid("مسیر فایل ذخیره‌شده فاکتور تامین نامعتبر است.");

            try
            {
                attachment.File = await files.ReadUploadedFileAsync(attachment.Url, cancellationToken);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return SupplyResult.Invalid("فایل ذخیره‌شده فاکتور تامین قابل خواندن نیست.");
            }

            if (attachment.File == null || attachment.File.Length == 0)
                return SupplyResult.Invalid("فایل ذخیره‌شده فاکتور تامین یافت نشد یا خالی است.");
        }

        var result = await ai.ProcessSupplyFactor(attachment, cancellationToken);
        return result.Success ? SupplyResult.Success(result.Data) : SupplyResult.Invalid(result.Error);
    }

    private static bool IsSupplyFactorFilePath(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return false;

        var parts = url.Replace('\\', '/').TrimStart('/').Split('/');
        if (parts.Length != 3 || !string.Equals(parts[0], "Uploaded", StringComparison.OrdinalIgnoreCase))
            return false;

        return string.Equals(parts[1], nameof(_AttachType.SupplyFactor), StringComparison.OrdinalIgnoreCase) ||
               (string.Equals(parts[1], "ContractAtt", StringComparison.OrdinalIgnoreCase) &&
                parts[2].StartsWith("SupplyFactor_", StringComparison.OrdinalIgnoreCase));
    }
}
