using CRM.Core.Domain.AppUsers.Entities;
using Microsoft.AspNetCore.Identity;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace CRM.EndPoint.FrontEnd.Services.CustomValidator
{
    public class CustomPasswordValidator : PasswordValidator<AppUser>
    {
        public const int MinimumLength = 3;

        public override Task<IdentityResult> ValidateAsync(UserManager<AppUser> manager, AppUser user, string password)
        {
            var errors = new List<IdentityError>();

            if (!string.IsNullOrEmpty(user.UserName) && password.ToLower().Contains(user.UserName.ToLower()))
            {
                errors.Add(new IdentityError
                {
                    Code = "PasswordContainsUserName",
                    Description = "کلمه عبور و نام کاربری نباید مثل هم باشند"
                });
            }
            if (password.Length < MinimumLength || (user.UserName?.Length ?? 0) < MinimumLength)
            {
                errors.Add(new IdentityError
                {
                    Code = "AccountPasswordMinimumLength",
                    Description = $"رمز عبور و نام کاربری باید حداقل {MinimumLength} نویسه داشته باشند."
                });
            }
            return Task.FromResult(errors.Count == 0 ? IdentityResult.Success : IdentityResult.Failed(errors.ToArray()));
        }

    }

    public class CustomPasswordValidator_OLD
        : IPasswordValidator<AppUser>
    {
        public Task<IdentityResult> ValidateAsync(UserManager<AppUser> manager,
            AppUser user, string password)
        {
            List<IdentityError> errors = new List<IdentityError>();
            if (password.ToLower().Contains(user.UserName.ToLower()))
            {
                errors.Add(new IdentityError
                {
                    Code = "PasswordContainsUserName",
                    Description = "Password cannot contain username"
                });
            }
            if (password.Contains("12345"))
            {
                errors.Add(new IdentityError
                {
                    Code = "PasswordContainsSequence",
                    Description = "Password cannot contain numeric sequence"
                });
            }
            return Task.FromResult(errors.Count == 0 ?
            IdentityResult.Success : IdentityResult.Failed(errors.ToArray()));
        }
    }
}
