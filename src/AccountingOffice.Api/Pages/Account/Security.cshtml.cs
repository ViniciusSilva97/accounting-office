using System.ComponentModel.DataAnnotations;
using AccountingOffice.Api.Security;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Audit;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Api.Pages.Account;

[Authorize(Policy = "OfficeMember")]
public sealed class SecurityModel(
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn,
    AccountingOfficeDbContext db,
    IApplicationClock clock) : PageModel
{
    [BindProperty]
    public SecurityInput Input { get; set; } = new();

    public bool IsEnabled { get; private set; }
    public bool IsConfirming { get; private set; }
    public int RecoveryCodesLeft { get; private set; }
    public string SharedKey { get; private set; } = string.Empty;
    public string QrCodeImageData { get; private set; } = string.Empty;
    public IReadOnlyCollection<string> RecoveryCodes { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync()
    {
        PreventCaching();
        var user = await users.GetUserAsync(User);
        if (user?.UserKind != ApplicationUserKind.OfficeMember)
            return Forbid();

        await LoadStatusAsync(user);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string? operation, CancellationToken ct)
    {
        PreventCaching();
        if (operation is not ("prepare" or "enable" or "regenerate"))
            return BadRequest();

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = await users.GetUserAsync(User);
        if (user?.UserKind != ApplicationUserKind.OfficeMember)
            return Forbid();

        var lockKey = $"office-mfa:{user.Id:D}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", ct);
        await db.Entry(user).ReloadAsync(ct);
        if (await signIn.ValidateSecurityStampAsync(User) is null || !await signIn.CanSignInAsync(user))
            return Forbid();

        await LoadStatusAsync(user);
        if (user.TwoFactorEnabled && operation != "regenerate")
            return RedirectToPage();
        if (!user.TwoFactorEnabled && operation == "regenerate")
            return BadRequest();
        IsConfirming = operation == "enable";
        if (!ModelState.IsValid)
            return Page();

        if (await users.IsLockedOutAsync(user))
        {
            ModelState.AddModelError(string.Empty, "Aguarde antes de tentar novamente.");
            return Page();
        }

        var valid = await users.CheckPasswordAsync(user, Input.Password);
        if (valid && operation != "prepare")
        {
            var code = Input.Code?.Replace(" ", string.Empty).Replace("-", string.Empty);
            valid = !string.IsNullOrEmpty(code) && await users.VerifyTwoFactorTokenAsync(
                user, TokenOptions.DefaultAuthenticatorProvider, code);
        }
        if (!valid)
        {
            if (!(await users.AccessFailedAsync(user)).Succeeded)
                throw new InvalidOperationException("Não foi possível registrar a tentativa de autenticação.");
            await transaction.CommitAsync(ct);
            ModelState.AddModelError(string.Empty, "Senha ou código do autenticador inválido.");
            return Page();
        }

        if (!(await users.ResetAccessFailedCountAsync(user)).Succeeded)
            throw new InvalidOperationException("Não foi possível confirmar a autenticação.");

        if (operation == "prepare")
        {
            var key = await users.GetAuthenticatorKeyAsync(user);
            if (string.IsNullOrEmpty(key))
            {
                if (!(await users.ResetAuthenticatorKeyAsync(user)).Succeeded)
                    throw new InvalidOperationException("Não foi possível criar a chave do autenticador.");
                key = await users.GetAuthenticatorKeyAsync(user);
            }
            if (string.IsNullOrEmpty(key))
                throw new InvalidOperationException("A chave do autenticador está indisponível.");
            SharedKey = AuthenticatorEnrollment.FormatKey(key);
            QrCodeImageData = AuthenticatorEnrollment.BuildQrCodeImageData(key, user.Email ?? user.UserName ?? "colaborador");
            IsConfirming = true;
        }
        else
        {
            if (operation == "enable" && !(await users.SetTwoFactorEnabledAsync(user, true)).Succeeded)
                throw new InvalidOperationException("Não foi possível ativar o segundo fator.");
            RecoveryCodes = (await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 8))?.ToArray() ?? [];
            if (RecoveryCodes.Count != 8 || !(await users.UpdateSecurityStampAsync(user)).Succeeded)
                throw new InvalidOperationException("Não foi possível emitir os códigos de recuperação.");

            db.Set<SecurityAuditEvent>().Add(new SecurityAuditEvent(
                user.OfficeId, user.Id,
                operation == "enable" ? "office.mfa_enabled" : "office.mfa_recovery_codes_regenerated",
                null, clock.UtcNow));
            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
        await signIn.RefreshSignInAsync(user);
        await LoadStatusAsync(user);
        Input = new SecurityInput();
        ModelState.Clear();
        return Page();
    }

    private async Task LoadStatusAsync(ApplicationUser user)
    {
        IsEnabled = user.TwoFactorEnabled;
        RecoveryCodesLeft = await users.CountRecoveryCodesAsync(user);
    }

    private void PreventCaching()
    {
        Response.Headers.CacheControl = "no-store, no-cache";
        Response.Headers.Pragma = "no-cache";
    }

    public sealed class SecurityInput
    {
        [Required(ErrorMessage = "Informe sua senha atual.")]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        [StringLength(8)]
        public string? Code { get; set; }
    }
}
