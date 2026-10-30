using AccountingOffice.Application.Notifications;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.BusinessFiles;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.ServiceRequests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages;

[Authorize(Policy = "OfficeMember")]
public sealed class DashboardModel(
    GetOperationsDashboardHandler getDashboard,
    MarkInternalNotificationReadHandler markNotificationRead) : PageModel
{
    public OperationsDashboardSnapshot Dashboard { get; private set; } = null!;

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        await LoadAsync(cancellationToken);
    }

    public async Task<IActionResult> OnPostReadAsync(
        Guid notificationId,
        CancellationToken cancellationToken)
    {
        try
        {
            await markNotificationRead.HandleAsync(
                new MarkInternalNotificationReadCommand(
                    CurrentUser.TeamMemberId(User),
                    notificationId),
                cancellationToken);
            return RedirectToPage();
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(cancellationToken);
            return Page();
        }
    }

    public string RequestStatusLabel(ServiceRequestStatus status) => status switch
    {
        ServiceRequestStatus.Open => "Aberta",
        ServiceRequestStatus.InProgress => "Em andamento",
        ServiceRequestStatus.WaitingClient => "Aguardando cliente",
        _ => status.ToString(),
    };

    public string PriorityLabel(ServiceRequestPriority priority) => priority switch
    {
        ServiceRequestPriority.Normal => "Normal",
        ServiceRequestPriority.High => "Alta",
        ServiceRequestPriority.Urgent => "Urgente",
        _ => priority.ToString(),
    };

    public string DocumentStatusLabel(ClientDocumentStatus status) => status switch
    {
        ClientDocumentStatus.Received => "Recebido",
        ClientDocumentStatus.UnderReview => "Em análise",
        ClientDocumentStatus.ReadyForDelivery => "Pronto para entrega",
        _ => status.ToString(),
    };

    public string BusinessFileStatusLabel(BusinessFileStatus status) => status switch
    {
        BusinessFileStatus.Queued => "Na fila",
        BusinessFileStatus.Processing => "Em processamento",
        BusinessFileStatus.Failed => "Requer atenção",
        _ => status.ToString(),
    };

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        Dashboard = await getDashboard.HandleAsync(
            CurrentUser.TeamMemberId(User),
            cancellationToken);
    }
}

