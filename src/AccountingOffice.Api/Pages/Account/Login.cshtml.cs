using System.ComponentModel.DataAnnotations;
using AccountingOffice.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Account;

[AllowAnonymous]
public sealed class LoginModel(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager) : PageModel
{
    [BindProperty]
    public LoginInput Input { get; set; } = new();

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    public IActionResult OnGet()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return LocalRedirect(DestinationFor(User));
        }

        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        var user = await userManager.FindByEmailAsync(Input.Email.Trim());
        if (user is null)
        {
            ModelState.AddModelError(string.Empty, "E-mail ou senha inválidos.");
            return Page();
        }

        var result = await signInManager.PasswordSignInAsync(
            user,
            Input.Password,
            Input.RememberMe,
            lockoutOnFailure: true);
        if (result.RequiresTwoFactor)
        {
            return RedirectToPage(
                "/Account/LoginMfa",
                new { ReturnUrl, Input.RememberMe });
        }

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, "E-mail ou senha inválidos.");
            return Page();
        }

        if (user.UserKind == ApplicationUserKind.OfficeMember && Url.IsLocalUrl(ReturnUrl))
        {
            return LocalRedirect(ReturnUrl!);
        }

        return LocalRedirect(
            user.UserKind == ApplicationUserKind.ClientContact
                ? "/portal/setup-mfa"
                : "/clients");
    }

    private static string DestinationFor(System.Security.Claims.ClaimsPrincipal principal)
    {
        var kind = principal.FindFirst(AccountingClaimTypes.UserKind)?.Value;
        if (kind != ApplicationUserKind.ClientContact.ToString())
        {
            return "/clients";
        }

        return principal.HasClaim(AccountingClaimTypes.PortalAccessEnabled, "true")
            ? "/portal"
            : "/portal/setup-mfa";
    }

    public sealed class LoginInput
    {
        [Required(ErrorMessage = "Informe o e-mail.")]
        [EmailAddress(ErrorMessage = "Informe um e-mail válido.")]
        [Display(Name = "E-mail")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Informe a senha.")]
        [DataType(DataType.Password)]
        [Display(Name = "Senha")]
        public string Password { get; set; } = string.Empty;

        public bool RememberMe { get; set; }
    }
}

