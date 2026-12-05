using CRM.Core.ApplicationServices.Abstractions.Identity;
using CRM.Core.ApplicationServices.Security;
using CRM.Core.Domain.ReleaseNotes.Repositories;
using CRM.Core.Domain.AccessCatalog.Repositories;
namespace CRM.Core.ApplicationServices.ReleaseNotes.Services;
public sealed class ReleaseNoteAccess(CurrentActor actor, IDocumentReadAccess? access = null)
{
    public Task<bool> CanReadPublishedAsync(CancellationToken ct) =>
        access?.HasAsync("ReleaseNote", "ReadPublished", ct) ?? Task.FromResult(false);

    public async Task<ReleaseNoteReader> ReaderAsync(CancellationToken ct)
    {
        if (!await CanReadPublishedAsync(ct)) throw new UnauthorizedAccessException();
        var user = await actor.GetAsync(ct);
        return new(user.User.Id, user.Roles.ToArray(), user.User.IsCustomer, user.User.IsEmployee);
    }
    public async Task DemandAdminAsync(CancellationToken ct, string action = "View")
    {
        if (access == null || !await access.HasAsync("ReleaseNote", "View", ct) ||
            (action != "View" && !await access.HasAsync("ReleaseNote", action, ct)))
            throw new UnauthorizedAccessException();
    }
}
