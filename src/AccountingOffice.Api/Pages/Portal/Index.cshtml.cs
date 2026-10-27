using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Portal;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.ServiceRequests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Portal;

[Authorize(Policy = "ClientPortal")]
public sealed class IndexModel(
    GetPortalClientHandler getClient,
    GetPortalDashboardHandler getDashboard) : PageModel
{
    public PortalClientSnapshot Client { get; private set; } = null!;
    public PortalDashboardSnapshot Dashboard { get; private set; } = null!;

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        var clientId = CurrentUser.ClientId(User);
        var contactId = CurrentUser.ClientContactId(User);
        Client = await getClient.HandleAsync(
            clientId,
            contactId,
            cancellationToken);
        Dashboard = await getDashboard.HandleAsync(clientId, contactId, cancellationToken);
    }

    public string RequestStatusLabel(ServiceRequestStatus status) => status switch
    {
        ServiceRequestStatus.Open => "Aberta",
        ServiceRequestStatus.InProgress => "Em andamento",
        ServiceRequestStatus.WaitingClient => "Aguardando sua resposta",
        ServiceRequestStatus.Resolved => "Resolvida",
        ServiceRequestStatus.Cancelled => "Cancelada",
        _ => status.ToString(),
    };

    public string DocumentStatusLabel(ClientDocumentStatus status) => status switch
    {
        ClientDocumentStatus.Received => "Recebido",
        ClientDocumentStatus.UnderReview => "Em análise",
        ClientDocumentStatus.ReadyForDelivery => "Análise concluída",
        ClientDocumentStatus.Delivered => "Entregue",
        _ => status.ToString(),
    };
}

