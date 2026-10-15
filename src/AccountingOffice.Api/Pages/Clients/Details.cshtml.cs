using AccountingOffice.Application.Clients;
using AccountingOffice.Domain.Clients;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
public sealed class DetailsModel(
    GetClientHandler getClient,
    CompleteOnboardingTaskHandler completeTask) : PageModel
{
    public ClientSnapshot Client { get; private set; } = null!;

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
        Client = await getClient.HandleAsync(
            CurrentUser.TeamMemberId(User),
            id,
            cancellationToken);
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
}
