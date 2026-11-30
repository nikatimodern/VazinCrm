#nullable enable
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using CRM.Core.Domain.AppUsers.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace CRM.EndPoint.FrontEnd.Services.Accounts;

public sealed class AccountSessionStamp(IAccountUserRepository users, IOptions<IdentityOptions> identity)
{
    public async Task<bool> IsCurrentAsync(ClaimsPrincipal? principal, CancellationToken cancellationToken)
    {
        if (principal?.Identity?.IsAuthenticated != true)
            return false;

        var claims = identity.Value.ClaimsIdentity;
        var userId = principal.FindFirstValue(claims.UserIdClaimType);
        var stamp = principal.FindFirstValue(claims.SecurityStampClaimType);
        return !string.IsNullOrEmpty(userId) && !string.IsNullOrEmpty(stamp)
            && stamp == await users.GetSecurityStampAsync(userId, cancellationToken);
    }
}
