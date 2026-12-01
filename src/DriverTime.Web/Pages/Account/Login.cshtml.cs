using System.ComponentModel.DataAnnotations;
using DriverTime.Application;
using DriverTime.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;
using DriverTime.Web.Resources;

namespace DriverTime.Web.Pages.Account;

[AllowAnonymous]
public sealed class LoginModel(
    SignInManager<ApplicationUser> signInManager,
    UserManager<ApplicationUser> userManager,
    IStringLocalizer<SharedResources> text) : PageModel
{
    [BindProperty]
    public LoginInput Input { get; set; } = new();

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        var result = await signInManager.PasswordSignInAsync(
            Input.Email,
            Input.Password,
            isPersistent: false,
            lockoutOnFailure: true);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, text["Unable to log in with those credentials."]);
            return Page();
        }

        var user = await userManager.FindByEmailAsync(Input.Email);
        if (user is not null)
        {
            if (await userManager.IsInRoleAsync(user, AppRoles.Manager))
            {
                return LocalRedirect(RoleHomePage.For(AppRoles.Manager)!);
            }

            if (await userManager.IsInRoleAsync(user, AppRoles.Driver))
            {
                return LocalRedirect(RoleHomePage.For(AppRoles.Driver)!);
            }
        }

        await signInManager.SignOutAsync();
        ModelState.AddModelError(string.Empty, text["This account does not have an assigned application role."]);
        return Page();
    }

    public sealed class LoginInput
    {
        [Required]
        [EmailAddress]
        public string Email { get; set; } = string.Empty;

        [Required]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;
    }
}
