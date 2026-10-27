using System.ComponentModel.DataAnnotations;
using AccountingOffice.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Account;

[AllowAnonymous]
public sealed class LoginMfaModel(
    SignInManager<ApplicationUser> signInManager) : PageModel
{
    [BindProperty]
    public MfaInput Input { get; set; } = new();

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    [BindProperty(SupportsGet = true)]
    public bool RememberMe { get; set; }

    public async Task<IActionResult> OnGetAsync()
    {
        if (await signInManager.GetTwoFactorAuthenticationUserAsync() is null)
        {
            return RedirectToPage("/Account/Login");
        }

        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var user = await signInManager.GetTwoFactorAuthenticationUserAsync();
        if (user is null)
        {
            return RedirectToPage("/Account/Login");
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        var code = Input.Code.Replace(" ", string.Empty).Replace("-", string.Empty);
        var result = await signInManager.TwoFactorAuthenticatorSignInAsync(
            code,
            RememberMe,
            rememberClient: false);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, "Código inválido ou expirado.");
            return Page();
        }

        if (user.UserKind == ApplicationUserKind.OfficeMember && Url.IsLocalUrl(ReturnUrl))
        {
            return LocalRedirect(ReturnUrl!);
        }

        return LocalRedirect(
            user.UserKind == ApplicationUserKind.ClientContact ? "/portal" : "/clients");
    }

    public sealed class MfaInput
    {
        [Required(ErrorMessage = "Informe o código do autenticador.")]
        [StringLength(8)]
        public string Code { get; set; } = string.Empty;
    }
}

