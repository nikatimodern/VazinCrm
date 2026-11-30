using CRM.Core.ApplicationServices.Abstractions.Cqrs;
using CRM.Core.ApplicationServices.Accounts.Abstractions;
using CRM.Core.ApplicationServices.Accounts.Dtos;
using CRM.Core.Domain.AppUsers.Repositories;

namespace CRM.Core.ApplicationServices.Accounts.Commands.ChangeAccountPassword;

public sealed record ChangeAccountPasswordCommand(string? CurrentPassword, string? NewPassword, string? ConfirmPassword)
    : ICommand<AccountOutcome>
{
    public override string ToString() => nameof(ChangeAccountPasswordCommand);
}

public sealed class ChangeAccountPasswordCommandHandler(
    IAccountRequestContext context,
    IAccountUserRepository users,
    IAccountAuthentication authentication,
    IAccountAudit audit) : ICommandHandler<ChangeAccountPasswordCommand, AccountOutcome>
{
    public async Task<AccountOutcome> HandleAsync(ChangeAccountPasswordCommand request, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(context.UserId, cancellationToken);
        if (user is null) return new(401, "برای تغییر رمز عبور وارد حساب کاربری شوید.");
        if (string.IsNullOrEmpty(user.PasswordHash))
            return new(400, "این حساب رمز عبور ندارد. برای تعیین رمز عبور از فرایند بازیابی رمز عبور استفاده کنید.");

        var (current, next, confirmation) = request;
        if (string.IsNullOrWhiteSpace(current) || string.IsNullOrWhiteSpace(next) || string.IsNullOrWhiteSpace(confirmation))
            return new(400, "هر سه فیلد رمز عبور را وارد کنید.");
        if (next != confirmation)
            return new(400, "رمز عبور جدید و تکرار آن یکسان نیستند.");
        if (current == next)
            return new(400, "رمز عبور جدید باید با رمز عبور فعلی متفاوت باشد.");

        var result = await users.ChangePasswordAsync(user, current, next, cancellationToken);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(error => error.Code == "ConcurrencyFailure"))
                return new(409, "اطلاعات حساب هم‌زمان تغییر کرد. دوباره تلاش کنید.");

            return new(400, "تغییر رمز عبور انجام نشد.", Errors: result.Errors.Select(Localize).Distinct().ToList());
        }

        // Identity has committed the password and its new security stamp.
        context.ClearSession();
        await authentication.RevokeSessionsAsync(user);
        await audit.WriteAsync(user, AccountAuditAction.PasswordChanged, "تغییر رمز عبور توسط کاربر", CancellationToken.None);
        return new(200, "رمز عبور با موفقیت تغییر یافت.", new("Login"));
    }

    private static string Localize(AccountIdentityError error) => error.Code switch
    {
        "PasswordMismatch" => "رمز عبور فعلی اشتباه است.",
        "PasswordTooShort" => "رمز عبور جدید کوتاه‌تر از حد مجاز است.",
        "PasswordRequiresUniqueChars" => "رمز عبور جدید باید نویسه‌های متفاوت بیشتری داشته باشد.",
        "PasswordRequiresDigit" => "رمز عبور جدید باید شامل عدد باشد.",
        "PasswordRequiresLower" => "رمز عبور جدید باید شامل حرف کوچک انگلیسی باشد.",
        "PasswordRequiresUpper" => "رمز عبور جدید باید شامل حرف بزرگ انگلیسی باشد.",
        "PasswordRequiresNonAlphanumeric" => "رمز عبور جدید باید شامل یک نشانه مانند ! یا @ باشد.",
        "PasswordContainsUserName" or "AccountPasswordMinimumLength" => error.Description,
        _ => "تغییر رمز عبور انجام نشد. دوباره تلاش کنید."
    };
}
