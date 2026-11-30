using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;

namespace CRM.EndPoint.FrontEnd.Security;

// Compatibility attribute pending removal of all old call sites.
// The role argument is deliberately ignored. Actions retain exact operation/record checks.
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class LegacyCatalogRolesAttribute(string entity, string roles) : Attribute, IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        if (context.Result != null) return;
        if (context.HttpContext.User.Identity?.IsAuthenticated != true)
        {
            context.Result = new ChallengeResult();
            return;
        }
        var access = context.HttpContext.RequestServices.GetRequiredService<DocumentAccessPolicy>();
        if (!await access.HasViewAsync(entity, context.HttpContext.RequestAborted))
            context.Result = new ForbidResult();
    }
}
