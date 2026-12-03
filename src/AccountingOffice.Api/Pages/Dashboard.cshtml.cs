using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Appointments;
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
    MarkInternalNotificationReadHandler markNotificationRead,
    IFiscalPortfolioQuery fiscalPortfolio,
    IAppointmentService appointments,
    IApplicationClock clock) : PageModel
{
    public OperationsDashboardSnapshot Dashboard { get; private set; } = null!;

    public IReadOnlyList<FiscalPortfolioRow> FiscalPriorities { get; private set; } = [];
    public IReadOnlyList<AppointmentRow> TodaysAppointments { get; private set; } = [];
    public TimeZoneInfo TimeZone { get; private set; } = TimeZoneInfo.Utc;
    public DateOnly Today { get; private set; }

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

    public string DocumentNextActionLabel(ClientDocumentStatus status) => status switch
    {
        ClientDocumentStatus.Received => "Iniciar conferência",
        ClientDocumentStatus.UnderReview => "Concluir análise",
        ClientDocumentStatus.ReadyForDelivery => "Entregar ao cliente",
        _ => status.ToString(),
    };

    public string BusinessFileStatusLabel(BusinessFileStatus status) => status switch
    {
        BusinessFileStatus.Queued => "Na fila",
        BusinessFileStatus.Processing => "Em processamento",
        BusinessFileStatus.Failed => "Requer atenção",
        _ => status.ToString(),
    };

    public string QueueHealthLabel(BusinessFileQueueHealth health) => health switch
    {
        BusinessFileQueueHealth.Normal => "Fila operando normalmente",
        BusinessFileQueueHealth.Attention => "Fila requer revisão",
        BusinessFileQueueHealth.Stalled => "Possível paralisação da fila",
        _ => health.ToString(),
    };

    public string QueueHealthDescription(OperationsDashboardSnapshot dashboard) =>
        dashboard.BusinessFileQueueHealth switch
        {
            BusinessFileQueueHealth.Normal =>
                "Nenhum arquivo antigo ou com falha exige intervenção.",
            BusinessFileQueueHealth.Attention =>
                $"{dashboard.FailedBusinessFiles} arquivo(s) com falha controlada aguardam revisão.",
            BusinessFileQueueHealth.Stalled =>
                $"{dashboard.StaleQueuedBusinessFiles} item(ns) estão na fila há mais de 10 minutos e "
                + $"{dashboard.StaleProcessingBusinessFiles} processam há mais de 30 minutos.",
            _ => "Situação da fila indisponível.",
        };

    public string QueueHealthCssClass(BusinessFileQueueHealth health) =>
        health == BusinessFileQueueHealth.Normal ? "notice" : "search-warning";

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        var actorId = CurrentUser.TeamMemberId(User);
        Dashboard = await getDashboard.HandleAsync(actorId, cancellationToken);

        var overdue = await fiscalPortfolio.ReadAsync(actorId, null, FiscalPortfolioView.Overdue, cancellationToken);
        var dueToday = await fiscalPortfolio.ReadAsync(actorId, null, FiscalPortfolioView.Today, cancellationToken);
        FiscalPriorities = overdue.Rows.Concat(dueToday.Rows)
            .DistinctBy(row => (row.ClientId, row.Period))
            .Take(5).ToArray();

        var agenda = await appointments.ReadOfficeAsync(actorId, cancellationToken);
        TimeZone = agenda.TimeZone;
        var now = clock.UtcNow;
        Today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZone).DateTime);
        TodaysAppointments = agenda.Appointments
            .Where(item => item.Status != AppointmentStatus.Cancelled && item.FinishedAt is null
                && item.EndsAt > now
                && DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(item.StartsAt, TimeZone).DateTime) == Today)
            .OrderBy(item => item.StartsAt).Take(4).ToArray();
    }
}

