using System.ComponentModel.DataAnnotations;
using AccountingOffice.Application.Clients;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
public sealed class DetailsModel(
    GetClientHandler getClient,
    CompleteOnboardingTaskHandler completeTask,
    AddClientContactHandler addContact,
    IssuePortalInvitationHandler issueInvitation) : PageModel
{
    public ClientSnapshot Client { get; private set; } = null!;

    [BindProperty]
    public ContactInput Input { get; set; } = new();

    public bool CanChange => !User.IsInRole(TeamRole.Viewer.ToString());

    public string StatusLabel => Client.Status switch
    {
        ClientStatus.Onboarding => "Em implantação",
        ClientStatus.Active => "Ativo",
        ClientStatus.Suspended => "Suspenso",
        ClientStatus.Closed => "Encerrado",
        _ => Client.Status.ToString(),
    };

    public string ServiceScopeLabel => Client.ServiceScope switch
    {
        ServiceScope.Services => "Serviços",
        ServiceScope.Commerce => "Comércio",
        ServiceScope.Mixed => "Misto",
        _ => Client.ServiceScope.ToString(),
    };

    public async Task OnGetAsync(Guid id, CancellationToken cancellationToken)
    {
        await LoadClientAsync(id, cancellationToken);
    }

    public async Task<IActionResult> OnPostCompleteAsync(
        Guid id,
        Guid taskId,
        CancellationToken cancellationToken)
    {
        await completeTask.HandleAsync(
            new CompleteOnboardingTaskCommand(
                CurrentUser.TeamMemberId(User),
                id,
                taskId),
            cancellationToken);
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostAddContactAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            await LoadClientAsync(id, cancellationToken);
            return Page();
        }

        try
        {
            await addContact.HandleAsync(
                new AddClientContactCommand(
                    CurrentUser.TeamMemberId(User),
                    id,
                    Input.FullName,
                    Input.Email,
                    Input.Phone,
                    Input.Role),
                cancellationToken);
            return RedirectToPage(new { id });
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadClientAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostInviteAsync(
        Guid id,
        Guid contactId,
        CancellationToken cancellationToken)
    {
        try
        {
            var invitation = await issueInvitation.HandleAsync(
                new IssuePortalInvitationCommand(
                    CurrentUser.TeamMemberId(User),
                    id,
                    contactId),
                cancellationToken);
            TempData["Notice"] =
                $"Convite criado. Copie agora: {Request.Scheme}://{Request.Host}/portal/activate?token={invitation.Token} (válido até {invitation.ExpiresAt:dd/MM/yyyy HH:mm} UTC).";
            return RedirectToPage(new { id });
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadClientAsync(id, cancellationToken);
            return Page();
        }
    }

    public string ContactRoleLabel(ClientContactRole role) => role switch
    {
        ClientContactRole.Owner => "Sócio ou titular",
        ClientContactRole.Finance => "Financeiro",
        ClientContactRole.HumanResources => "Recursos humanos",
        ClientContactRole.Operational => "Operacional",
        ClientContactRole.Other => "Outro",
        _ => role.ToString(),
    };

    private async Task LoadClientAsync(Guid id, CancellationToken cancellationToken)
    {
        Client = await getClient.HandleAsync(
            CurrentUser.TeamMemberId(User),
            id,
            cancellationToken);
    }

    public sealed class ContactInput
    {
        [Required(ErrorMessage = "Informe o nome do contato.")]
        [StringLength(180)]
        public string FullName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Informe o e-mail do contato.")]
        [EmailAddress(ErrorMessage = "Informe um e-mail válido.")]
        [StringLength(320)]
        public string Email { get; set; } = string.Empty;

        [StringLength(30)]
        public string? Phone { get; set; }

        public ClientContactRole Role { get; set; } = ClientContactRole.Operational;
    }
}

