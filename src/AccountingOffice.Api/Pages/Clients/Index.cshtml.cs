using AccountingOffice.Application.Clients;
using AccountingOffice.Domain.Clients;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
public sealed class IndexModel(ListClientsHandler handler) : PageModel
{
    public IReadOnlyList<ClientSnapshot> Clients { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Clients = await handler.HandleAsync(
            CurrentUser.TeamMemberId(User),
            cancellationToken);
    }

    public string StatusLabel(ClientStatus status) => status switch
    {
        ClientStatus.Onboarding => "Em implantação",
        ClientStatus.Active => "Ativo",
        ClientStatus.Suspended => "Suspenso",
        ClientStatus.Closed => "Encerrado",
        _ => status.ToString(),
    };

    public string ServiceScopeLabel(ServiceScope scope) => scope switch
    {
        ServiceScope.Services => "Serviços",
        ServiceScope.Commerce => "Comércio",
        ServiceScope.Mixed => "Misto",
        _ => scope.ToString(),
    };
}

