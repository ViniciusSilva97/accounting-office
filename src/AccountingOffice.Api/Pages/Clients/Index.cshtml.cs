using System.Globalization;
using AccountingOffice.Application.Clients;
using AccountingOffice.Domain.Clients;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
public sealed class IndexModel(ListClientsHandler handler) : PageModel
{
    public IReadOnlyList<ClientSnapshot> Clients { get; private set; } = [];

    public IReadOnlyList<ClientSnapshot> VisibleClients { get; private set; } = [];
    public ClientSnapshot? SelectedClient { get; private set; }
    public string Query { get; private set; } = string.Empty;
    public ClientStatus? SelectedStatus { get; private set; }

    public async Task OnGetAsync(string? q, ClientStatus? status, Guid? selected, CancellationToken cancellationToken)
    {
        Clients = await handler.HandleAsync(
            CurrentUser.TeamMemberId(User),
            cancellationToken);

        Query = q?.Trim() ?? string.Empty;
        SelectedStatus = status is { } value && Enum.IsDefined(value) ? value : null;
        var compare = CultureInfo.GetCultureInfo("pt-BR").CompareInfo;
        VisibleClients = Clients.Where(client =>
            (SelectedStatus is null || client.Status == SelectedStatus)
            && (Query.Length == 0
                || compare.IndexOf(client.LegalName, Query, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0
                || compare.IndexOf(client.TradeName, Query, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0
                || client.TaxId.Contains(Query, StringComparison.Ordinal)))
            .ToArray();

        SelectedClient = VisibleClients.FirstOrDefault(client => client.Id == selected)
            ?? VisibleClients.FirstOrDefault();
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
