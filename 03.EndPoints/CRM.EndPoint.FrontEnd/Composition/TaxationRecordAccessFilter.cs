using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CRM.Core.ApplicationServices.Taxation.Commands.EnqueueTaxReference;
using CRM.Core.Domain.AccessCatalog.Repositories;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CRM.EndPoint.FrontEnd.Composition;

internal sealed class TaxationRecordAccessFilter(IDocumentAccess access) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var action = ((ControllerActionDescriptor)context.ActionDescriptor).ActionName;
        var ct = context.HttpContext.RequestAborted;
        var kind = action switch
        {
            "Preview" or "PreviewExport" or "Snapshot" or "Enqueue" => "Factor",
            "GetSnapshot" => "Snapshot",
            "EnqueueReference" or "EnqueuePayment" or "Submit" or "Dispatch" or "Inquire" or "WorkFolder" => "Dispatch",
            "SubmitPayment" or "PaymentState" => "Payment",
            _ => null
        };
        if (kind != null && (!context.ActionArguments.TryGetValue("id", out var rawId) || rawId is not Guid id ||
            !await access.CanTaxationRecordAsync(kind, id, ct)))
        {
            context.Result = new ForbidResult();
            return;
        }
        if (action == "EnqueueBatch" && context.ActionArguments.TryGetValue("factorIds", out var rawIds) &&
            rawIds is IReadOnlyList<Guid> ids)
            foreach (var factorId in ids)
                if (!await access.CanTaxationRecordAsync("Factor", factorId, ct))
                {
                    context.Result = new ForbidResult();
                    return;
                }
        if (context.ActionArguments.TryGetValue("body", out var body) && body is TaxReferenceRequest reference &&
            reference.FactorId.HasValue && !await access.CanTaxationRecordAsync("Factor", reference.FactorId.Value, ct))
        {
            context.Result = new ForbidResult();
            return;
        }
        await next();
    }
}
