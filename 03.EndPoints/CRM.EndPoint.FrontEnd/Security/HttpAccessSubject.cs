using System.Security.Claims;
using CRM.Core.Domain.AccessCatalog.Repositories;
using Microsoft.AspNetCore.Http;

namespace CRM.EndPoint.FrontEnd.Security;

public sealed class HttpAccessSubject(IHttpContextAccessor context) : IAccessSubject
{
    public string UserId => context.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    public bool IsAuthenticated => context.HttpContext?.User.Identity?.IsAuthenticated == true;
}
