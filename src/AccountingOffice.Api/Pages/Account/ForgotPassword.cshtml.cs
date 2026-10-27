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
public sealed class ForgotPasswordModel(
    UserManager<ApplicationUser> userManager,
    IPasswordResetEmailSender emailSender,
    PasswordResetAuditRecorder auditRecorder,
    ILogger<ForgotPasswordModel> logger) : PageModel
{
    [BindProperty]
    public ForgotPasswordInput Input { get; set; } = new();

    public void OnGet()
    {
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        var user = await userManager.FindByEmailAsync(Input.Email.Trim());
        if (user is not null && user.EmailConfirmed)
        {
            var token = await userManager.GeneratePasswordResetTokenAsync(user);
            var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
            var resetUrl = Url.Page(
                "/Account/ResetPassword",
                pageHandler: null,
                values: new { email = user.Email, code = encodedToken },
                protocol: Request.Scheme);

            if (resetUrl is not null)
            {
                await auditRecorder.RecordAsync(
                    user,
                    "identity.password_reset_requested",
                    "self_service",
                    cancellationToken);
                try
                {
                    await emailSender.SendAsync(user, resetUrl, cancellationToken);
                }
                catch (Exception exception)
                {
                    logger.LogError(
                        exception,
                        "Não foi possível entregar a recuperação de senha para o usuário {UserId}.",
                        user.Id);
                }
            }
        }

        return RedirectToPage("/Account/ForgotPasswordConfirmation");
    }

    public sealed class ForgotPasswordInput
    {
        [Required(ErrorMessage = "Informe o e-mail.")]
        [EmailAddress(ErrorMessage = "Informe um e-mail válido.")]
        [Display(Name = "E-mail")]
        public string Email { get; set; } = string.Empty;
    }
}

