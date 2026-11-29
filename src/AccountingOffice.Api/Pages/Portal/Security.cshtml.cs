using System.ComponentModel.DataAnnotations;
using AccountingOffice.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Portal;

[Authorize(Policy = "ClientPortal")]
public sealed class SecurityModel(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager) : PageModel
{
    [BindProperty]
    public SecurityInput Input { get; set; } = new();

    public bool IsEnabled { get; private set; }
    public int RecoveryCodesLeft { get; private set; }

    public IReadOnlyCollection<string> NewRecoveryCodes { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync()
    {
        PreventSensitiveResponseCaching();
        var user = await RequireExternalUserAsync();
        if (user is null)
        {
            return Forbid();
        }

        await LoadStatusAsync(user);
        return Page();
    }

    public async Task<IActionResult> OnPostRegenerateAsync()
    {
        PreventSensitiveResponseCaching();
        var user = await RequireExternalUserAsync();
        if (user is null)
        {
            return Forbid();
        }

        if (!await ValidateReauthenticationAsync(user))
        {
            await LoadStatusAsync(user);
            return Page();
        }

        NewRecoveryCodes = (await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 8))
            ?.ToArray() ?? [];
        await LoadStatusAsync(user);
        Input = new SecurityInput();
        ModelState.Clear();
        return Page();
    }

    public async Task<IActionResult> OnPostResetAuthenticatorAsync()
    {
        PreventSensitiveResponseCaching();
        var user = await RequireExternalUserAsync();
        if (user is null)
        {
            return Forbid();
        }

        if (!await ValidateReauthenticationAsync(user))
        {
            await LoadStatusAsync(user);
            return Page();
        }

        user.PortalAccessEnabled = false;
        if (!(await userManager.UpdateAsync(user)).Succeeded
            || !(await userManager.SetTwoFactorEnabledAsync(user, false)).Succeeded
            || !(await userManager.ResetAuthenticatorKeyAsync(user)).Succeeded
            || !(await userManager.UpdateSecurityStampAsync(user)).Succeeded)
        {
            ModelState.AddModelError(string.Empty, "Não foi possível trocar o autenticador.");
            await LoadStatusAsync(user);
            return Page();
        }

        await signInManager.RefreshSignInAsync(user);
        return LocalRedirect("/portal/setup-mfa");
    }

    private async Task<bool> ValidateReauthenticationAsync(ApplicationUser user)
    {
        if (!ModelState.IsValid)
        {
            return false;
        }

        var passwordIsValid = await userManager.CheckPasswordAsync(user, Input.Password);
        var code = Input.AuthenticatorCode.Replace(" ", string.Empty).Replace("-", string.Empty);
        var authenticatorIsValid = await userManager.VerifyTwoFactorTokenAsync(
            user,
            TokenOptions.DefaultAuthenticatorProvider,
            code);
        if (passwordIsValid && authenticatorIsValid)
        {
            return true;
        }

        ModelState.AddModelError(string.Empty, "Senha ou código do autenticador inválido.");
        return false;
    }

    private async Task<ApplicationUser?> RequireExternalUserAsync()
    {
        var user = await userManager.GetUserAsync(User);
        return user?.UserKind == ApplicationUserKind.ClientContact ? user : null;
    }

    private async Task LoadStatusAsync(ApplicationUser user)
    {
        IsEnabled = user.TwoFactorEnabled;
        RecoveryCodesLeft = await userManager.CountRecoveryCodesAsync(user);
    }

    private void PreventSensitiveResponseCaching()
    {
        Response.Headers.CacheControl = "no-store, no-cache";
        Response.Headers.Pragma = "no-cache";
    }

    public sealed class SecurityInput
    {
        [Required(ErrorMessage = "Informe sua senha atual.")]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        [Required(ErrorMessage = "Informe o código do autenticador.")]
        [StringLength(8)]
        public string AuthenticatorCode { get; set; } = string.Empty;
    }
}
