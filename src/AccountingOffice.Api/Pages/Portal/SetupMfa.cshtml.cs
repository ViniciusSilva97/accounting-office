using System.ComponentModel.DataAnnotations;
using AccountingOffice.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using QRCoder;

namespace AccountingOffice.Api.Pages.Portal;

[Authorize]
public sealed class SetupMfaModel(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager) : PageModel
{
    [BindProperty]
    public MfaInput Input { get; set; } = new();

    public string SharedKey { get; private set; } = string.Empty;

    public string QrCodeImageData { get; private set; } = string.Empty;

    public IReadOnlyCollection<string> RecoveryCodes { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync()
    {
        PreventSensitiveResponseCaching();
        var user = await RequirePendingExternalUserAsync();
        if (user is null)
        {
            return Forbid();
        }

        if (user.PortalAccessEnabled && user.TwoFactorEnabled)
        {
            return LocalRedirect("/portal");
        }

        await LoadKeyAsync(user);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        PreventSensitiveResponseCaching();
        var user = await RequirePendingExternalUserAsync();
        if (user is null)
        {
            return Forbid();
        }

        if (!ModelState.IsValid)
        {
            await LoadKeyAsync(user);
            return Page();
        }

        var code = Input.Code.Replace(" ", string.Empty).Replace("-", string.Empty);
        var valid = await userManager.VerifyTwoFactorTokenAsync(
            user,
            TokenOptions.DefaultAuthenticatorProvider,
            code);
        if (!valid)
        {
            ModelState.AddModelError(string.Empty, "Código inválido ou expirado.");
            await LoadKeyAsync(user);
            return Page();
        }

        var enabled = await userManager.SetTwoFactorEnabledAsync(user, true);
        if (!enabled.Succeeded)
        {
            ModelState.AddModelError(string.Empty, "Não foi possível ativar o MFA.");
            await LoadKeyAsync(user);
            return Page();
        }

        user.PortalAccessEnabled = true;
        var updated = await userManager.UpdateAsync(user);
        if (!updated.Succeeded)
        {
            ModelState.AddModelError(string.Empty, "Não foi possível liberar o portal.");
            await LoadKeyAsync(user);
            return Page();
        }

        RecoveryCodes = (await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 8))
            ?.ToArray() ?? [];
        await signInManager.RefreshSignInAsync(user);
        await LoadKeyAsync(user);
        return Page();
    }

    private async Task<ApplicationUser?> RequirePendingExternalUserAsync()
    {
        var user = await userManager.GetUserAsync(User);
        return user?.UserKind == ApplicationUserKind.ClientContact ? user : null;
    }

    private async Task LoadKeyAsync(ApplicationUser user)
    {
        var key = await userManager.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(key))
        {
            var reset = await userManager.ResetAuthenticatorKeyAsync(user);
            if (!reset.Succeeded)
            {
                throw new InvalidOperationException("Não foi possível criar a chave do autenticador.");
            }

            key = await userManager.GetAuthenticatorKeyAsync(user);
            await signInManager.RefreshSignInAsync(user);
        }

        var rawKey = key ?? string.Empty;
        SharedKey = FormatKey(rawKey);
        QrCodeImageData = BuildQrCodeImageData(rawKey, user.Email ?? user.UserName ?? "contato");
    }

    private static string BuildQrCodeImageData(string key, string accountName)
    {
        const string issuer = "Accounting Office";
        var label = $"{issuer}:{accountName}";
        var uri = $"otpauth://totp/{Uri.EscapeDataString(label)}"
            + $"?secret={Uri.EscapeDataString(key)}"
            + $"&issuer={Uri.EscapeDataString(issuer)}&digits=6&period=30";
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(uri, QRCodeGenerator.ECCLevel.Q);
        using var qrCode = new PngByteQRCode(data);
        return $"data:image/png;base64,{Convert.ToBase64String(qrCode.GetGraphic(8))}";
    }

    private void PreventSensitiveResponseCaching()
    {
        Response.Headers.CacheControl = "no-store, no-cache";
        Response.Headers.Pragma = "no-cache";
    }

    private static string FormatKey(string key) => string.Join(
        ' ',
        Enumerable.Range(0, (key.Length + 3) / 4)
            .Select(index => key.Substring(index * 4, Math.Min(4, key.Length - index * 4))));

    public sealed class MfaInput
    {
        [Required(ErrorMessage = "Informe o código do autenticador.")]
        [StringLength(8)]
        public string Code { get; set; } = string.Empty;
    }
}

