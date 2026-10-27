using System.ComponentModel.DataAnnotations;
using System.Text;
using AccountingOffice.Api.Security;
using AccountingOffice.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;

namespace AccountingOffice.Api.Pages.Account;

[AllowAnonymous]
public sealed class ResetPasswordModel(
    UserManager<ApplicationUser> userManager,
    PasswordResetAuditRecorder auditRecorder) : PageModel
{
    [BindProperty]
    public ResetPasswordInput Input { get; set; } = new();

    public IActionResult OnGet(string? email, string? code)
    {
        PreventSensitiveResponseCaching();
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(code))
        {
            return RedirectToPage("/Account/Login");
        }

        Input.Email = email;
        Input.Code = code;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        PreventSensitiveResponseCaching();
        if (!ModelState.IsValid)
        {
            return Page();
        }

        var user = await userManager.FindByEmailAsync(Input.Email.Trim());
        if (user is null)
        {
            return RedirectToPage("/Account/ResetPasswordConfirmation");
        }

        string token;
        try
        {
            token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(Input.Code));
        }
        catch (FormatException)
        {
            ModelState.AddModelError(string.Empty, "O link de recuperação é inválido ou expirou.");
            return Page();
        }

        var result = await userManager.ResetPasswordAsync(user, token, Input.Password);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(error => error.Code.Contains("Token", StringComparison.OrdinalIgnoreCase)))
            {
                ModelState.AddModelError(string.Empty, "O link de recuperação é inválido ou expirou.");
            }
            else
            {
                foreach (var error in result.Errors)
                {
                    ModelState.AddModelError(string.Empty, PasswordErrorMessage(error.Code));
                }
            }

            return Page();
        }

        await userManager.ResetAccessFailedCountAsync(user);
        await userManager.SetLockoutEndDateAsync(user, null);
        await auditRecorder.RecordAsync(
            user,
            "identity.password_reset_completed",
            "self_service",
            cancellationToken);
        return RedirectToPage("/Account/ResetPasswordConfirmation");
    }

    private void PreventSensitiveResponseCaching()
    {
        Response.Headers.CacheControl = "no-store, no-cache";
        Response.Headers.Pragma = "no-cache";
    }

    private static string PasswordErrorMessage(string code) => code switch
    {
        "PasswordTooShort" => "A senha deve ter ao menos 10 caracteres.",
        "PasswordRequiresDigit" => "A senha deve conter um número.",
        "PasswordRequiresLower" => "A senha deve conter uma letra minúscula.",
        "PasswordRequiresUpper" => "A senha deve conter uma letra maiúscula.",
        "PasswordRequiresNonAlphanumeric" => "A senha deve conter um símbolo.",
        _ => "Não foi possível redefinir a senha.",
    };

    public sealed class ResetPasswordInput
    {
        [Required]
        [EmailAddress]
        public string Email { get; set; } = string.Empty;

        [Required]
        public string Code { get; set; } = string.Empty;

        [Required(ErrorMessage = "Crie uma senha.")]
        [StringLength(100, MinimumLength = 10, ErrorMessage = "A senha deve ter ao menos 10 caracteres.")]
        [DataType(DataType.Password)]
        [Display(Name = "Nova senha")]
        public string Password { get; set; } = string.Empty;

        [Required(ErrorMessage = "Confirme a senha.")]
        [DataType(DataType.Password)]
        [Compare(nameof(Password), ErrorMessage = "As senhas não coincidem.")]
        [Display(Name = "Confirme a nova senha")]
        public string ConfirmPassword { get; set; } = string.Empty;
    }
}

