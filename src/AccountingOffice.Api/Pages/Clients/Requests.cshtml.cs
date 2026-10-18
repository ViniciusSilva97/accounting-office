using AccountingOffice.Application.Clients;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.ServiceRequests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
public sealed class RequestsModel(
    GetClientHandler getClient,
    ListClientServiceRequestsHandler listRequests,
    TriageServiceRequestHandler triageRequest) : PageModel
{
    public ClientSnapshot Client { get; private set; } = null!;

    public IReadOnlyList<ServiceRequestSnapshot> Requests { get; private set; } = [];

    public bool CanChange => !User.IsInRole(TeamRole.Viewer.ToString());

    public async Task OnGetAsync(Guid id, CancellationToken cancellationToken)
    {
        await LoadAsync(id, cancellationToken);
    }

    public async Task<IActionResult> OnPostTriageAsync(
        Guid id,
        Guid requestId,
        ServiceRequestStatus status,
        ServiceRequestPriority priority,
        DateOnly? dueDate,
        CancellationToken cancellationToken)
    {
        try
        {
            await triageRequest.HandleAsync(
                new TriageServiceRequestCommand(
                    CurrentUser.TeamMemberId(User),
                    id,
                    requestId,
                    status,
                    priority,
                    dueDate),
                cancellationToken);
            TempData["Notice"] = "Solicitação atualizada.";
            return RedirectToPage(new { id });
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public string TypeLabel(ServiceRequestType type) => type switch
    {
        ServiceRequestType.General => "Geral",
        ServiceRequestType.Document => "Documento",
        ServiceRequestType.Fiscal => "Fiscal",
        ServiceRequestType.Accounting => "Contábil",
        ServiceRequestType.Payroll => "Folha de pagamento",
        _ => type.ToString(),
    };

    public string PriorityLabel(ServiceRequestPriority priority) => priority switch
    {
        ServiceRequestPriority.Normal => "Normal",
        ServiceRequestPriority.High => "Alta",
        ServiceRequestPriority.Urgent => "Urgente",
        _ => priority.ToString(),
    };

    public string StatusLabel(ServiceRequestStatus status) => status switch
    {
        ServiceRequestStatus.Open => "Aberta",
        ServiceRequestStatus.InProgress => "Em andamento",
        ServiceRequestStatus.WaitingClient => "Aguardando cliente",
        ServiceRequestStatus.Resolved => "Resolvida",
        ServiceRequestStatus.Cancelled => "Cancelada",
        _ => status.ToString(),
    };

    private async Task LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        var actorId = CurrentUser.TeamMemberId(User);
        Client = await getClient.HandleAsync(actorId, id, cancellationToken);
        Requests = await listRequests.HandleAsync(actorId, id, cancellationToken);
    }
}
