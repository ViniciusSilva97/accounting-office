using System.ComponentModel.DataAnnotations;
using AccountingOffice.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Account;

[AllowAnonymous]
public sealed class LoginRecoveryModel(
    SignInManager<ApplicationUser> signInManager) : PageModel
{
    [BindProperty]
    public RecoveryInput Input { get; set; } = new();

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    [BindProperty(SupportsGet = true)]
    public bool RememberMe { get; set; }

    public async Task<IActionResult> OnGetAsync()
    {
        PreventSensitiveResponseCaching();
        if (await signInManager.GetTwoFactorAuthenticationUserAsync() is null)
        {
            return RedirectToPage("/Account/Login");
        }

        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        PreventSensitiveResponseCaching();
        var user = await signInManager.GetTwoFactorAuthenticationUserAsync();
        if (user is null)
        {
            return RedirectToPage("/Account/Login");
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        var code = Input.Code.Trim().Replace(" ", string.Empty);
        var result = await signInManager.TwoFactorRecoveryCodeSignInAsync(code);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, "Código de recuperação inválido ou já utilizado.");
            return Page();
        }

        if (user.UserKind == ApplicationUserKind.OfficeMember && Url.IsLocalUrl(ReturnUrl))
        {
            return LocalRedirect(ReturnUrl!);
        }

        return LocalRedirect(
            user.UserKind == ApplicationUserKind.ClientContact ? "/portal" : "/clients");
    }

    private void PreventSensitiveResponseCaching()
    {
        Response.Headers.CacheControl = "no-store, no-cache";
        Response.Headers.Pragma = "no-cache";
    }

    public sealed class RecoveryInput
    {
        [Required(ErrorMessage = "Informe um código de recuperação.")]
        [StringLength(32)]
        public string Code { get; set; } = string.Empty;
    }
}

