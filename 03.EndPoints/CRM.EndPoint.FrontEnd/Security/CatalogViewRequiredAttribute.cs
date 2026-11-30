using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;

namespace CRM.EndPoint.FrontEnd.Security;

// A mandatory View grant; actions additionally enforce their exact operation and record scope.
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class CatalogViewRequiredAttribute(string entity) : Attribute, IAsyncAuthorizationFilter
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
