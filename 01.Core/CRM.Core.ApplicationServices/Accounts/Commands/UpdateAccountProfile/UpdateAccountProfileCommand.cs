using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.Accounts.Abstractions;
using CRM.Core.ApplicationServices.Accounts.Dtos;
using CRM.Core.ApplicationServices.Accounts.Services;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.Core.Domain.AppUsers.Repositories;

namespace CRM.Core.ApplicationServices.Accounts.Commands.UpdateAccountProfile;

public sealed record UpdateAccountProfileCommand(string? FirstName, string? LastName, string? PhoneNumber, int ImageStatus, AccountUpload? Image) : ICommand<UpdateAccountProfileResult>
{
    public override string ToString() => nameof(UpdateAccountProfileCommand);
}

public sealed record UpdateAccountProfileResult(string? PersonImageUrl);

public sealed class UpdateAccountProfileCommandHandler(IAccountUserRepository users, IAccountRequestContext context, IAccountImages images) : ICommandHandler<UpdateAccountProfileCommand, UpdateAccountProfileResult>
{
    public async Task<UpdateAccountProfileResult> HandleAsync(UpdateAccountProfileCommand request, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(context.UserId, cancellationToken) ?? throw new UnauthorizedAccessException();
        var oldUrl = user.PersonImageUrl;
        string? newUrl = null;
        switch (request.ImageStatus)
        {
            case 0:
                break;
            case 1:
                user.PersonImage = null;
                user.PersonImageUrl = null;
                break;
            case 2:
                var image = images.Save(request.Image ?? throw new ArgumentNullException(nameof(request.Image)));
                newUrl = image.Url;
                // Keep legacy binary consumers compatible until their migration is complete.
                user.PersonImage = image.Image;
                user.PersonImageUrl = newUrl;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(request.ImageStatus));
        }

        user.FirstName = request.FirstName;
        user.LastName = request.LastName;
        user.PhoneNumber = request.PhoneNumber;
        try
        {
            await users.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            if (newUrl is not null) images.Delete(newUrl);
            throw;
        }

        if (request.ImageStatus is 1 or 2 && oldUrl != user.PersonImageUrl)
            images.Delete(oldUrl);

        return new(user.PersonImageUrl);
    }
}
