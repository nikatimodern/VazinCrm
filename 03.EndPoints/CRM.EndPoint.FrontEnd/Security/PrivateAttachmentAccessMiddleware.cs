using System;
using System.Linq;
using System.Threading.Tasks;
using CRM.Core.Domain.Attachments.Enum;
using Microsoft.AspNetCore.Http;

namespace CRM.EndPoint.FrontEnd.Security;

// Keep existing URLs for private chat/contract files, but enforce ownership before
// the static-file middleware runs. Unregistered and deleted files fail closed.
public sealed class PrivateAttachmentAccessMiddleware(RequestDelegate next)
{
    public static bool Matches(PathString path) =>
        Enum.GetNames<_AttachType>().Any(folder => path.StartsWithSegments("/Uploaded/" + folder, StringComparison.OrdinalIgnoreCase)) ||
        path.StartsWithSegments("/Uploaded/ContractAtt", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWithSegments("/Uploaded/AcceptedPreFactorImg", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWithSegments("/Uploaded/DocFile", StringComparison.OrdinalIgnoreCase);

    public async Task InvokeAsync(HttpContext context, DocumentAccessPolicy access)
    {
        context.Response.Headers["Cache-Control"] = "private, no-store";
        if (context.User.Identity?.IsAuthenticated != true)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        var permitted = await access.CanReadAttachmentPathAsync(context.Request.Path.Value ?? "", context.RequestAborted);
        if (!permitted)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        await next(context);
    }
}
