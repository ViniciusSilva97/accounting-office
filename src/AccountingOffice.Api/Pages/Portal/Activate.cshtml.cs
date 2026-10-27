using System.ComponentModel.DataAnnotations;
using AccountingOffice.Application.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Portal;

[AllowAnonymous]
public sealed class ActivateModel(
    GetPortalInvitationHandler getInvitation,
    ActivatePortalInvitationHandler activateInvitation,
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public string Token { get; set; } = string.Empty;

    [BindProperty]
    public ActivationInput Input { get; set; } = new();

    public PortalActivationPreview? Invitation { get; private set; }

    public string? ErrorMessage { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        await LoadInvitationAsync(cancellationToken);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            await LoadInvitationAsync(cancellationToken);
            return Page();
        }

        try
        {
            var result = await activateInvitation.HandleAsync(
                new ActivatePortalInvitationCommand(Token, Input.Password),
                cancellationToken);
            var user = await userManager.FindByIdAsync(result.UserId.ToString());
            if (user is null)
            {
                throw new DomainNotFoundException("A identidade criada não foi encontrada.");
            }

            await signInManager.SignInAsync(user, isPersistent: false);
            return LocalRedirect("/portal/setup-mfa");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadInvitationAsync(cancellationToken);
            return Page();
        }
    }

    private async Task LoadInvitationAsync(CancellationToken cancellationToken)
    {
        try
        {
            Invitation = await getInvitation.HandleAsync(Token, cancellationToken);
        }
        catch (DomainException exception)
        {
            ErrorMessage = exception.Message;
        }
    }

    public sealed class ActivationInput
    {
        [Required(ErrorMessage = "Crie uma senha.")]
        [StringLength(100, MinimumLength = 10, ErrorMessage = "A senha deve ter ao menos 10 caracteres.")]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        [Required(ErrorMessage = "Confirme a senha.")]
        [DataType(DataType.Password)]
        [Compare(nameof(Password), ErrorMessage = "As senhas não coincidem.")]
        public string ConfirmPassword { get; set; } = string.Empty;
    }
}

