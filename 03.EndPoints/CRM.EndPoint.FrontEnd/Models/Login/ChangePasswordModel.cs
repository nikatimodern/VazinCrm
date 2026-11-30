#nullable enable
namespace CRM.EndPoint.FrontEnd.Models.Login;

public sealed class ChangePasswordModel
{
    public string? CurrentPassword { get; init; }
    public string? NewPassword { get; init; }
    public string? ConfirmPassword { get; init; }
}
