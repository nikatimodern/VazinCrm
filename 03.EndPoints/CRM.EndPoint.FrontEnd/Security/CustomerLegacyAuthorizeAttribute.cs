using System;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CRM.EndPoint.FrontEnd.Security;

// Compatibility marker. Customer actions and handlers enforce their specific catalog grant.
// No role or rollout flag is an authorization input.
public enum CustomerLegacyMode { NotCustomerOnly, Managers, Admin }

[AttributeUsage(AttributeTargets.Method)]
public sealed class CustomerLegacyAuthorizeAttribute(CustomerLegacyMode mode) : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (context.HttpContext.User.Identity?.IsAuthenticated != true)
            context.Result = new ChallengeResult();
    }
}
