using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Offices;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PayrollModel(
    GetClientHandler getClient, IAdmissionEmploymentService admissionEmployment, OfficeTimeZoneResolver timeZoneResolver) : PageModel
{
    public ClientSnapshot Client { get; private set; } = null!;
    public AdmissionEmploymentWorkspace Workspace { get; private set; } = null!;
    public IReadOnlyList<PayrollJobChangeSnapshot> JobChanges { get; private set; } = [];
    public IReadOnlyList<PayrollVacationSnapshot> Vacations { get; private set; } = [];
    public TimeZoneInfo OfficeTimeZone { get; private set; } = TimeZoneInfo.Utc;
    public bool CanChange => !User.IsInRole(TeamRole.Viewer.ToString());

    [BindProperty(Name = "trabalhador", SupportsGet = true)]
    public Guid? WorkerId { get; set; }

    [BindProperty(Name = "entregaPendente", SupportsGet = true)]
    public bool PendingReceiptsOnly { get; set; }

    public string? PendingReceiptsFilter => PendingReceiptsOnly ? "true" : null;

    public Task OnGetAsync(Guid id, CancellationToken cancellationToken) => LoadAsync(id, cancellationToken);

    public async Task<IActionResult> OnPostPlanJobChangeAsync(
        Guid id, Guid requestId, string? jobTitle, DateOnly? effectiveDate, CancellationToken cancellationToken)
    {
        try
        {
            if (!ModelState.IsValid || effectiveDate is null)
            {
                throw new DomainValidationException("Informe o cargo e a data prevista da alteração.");
            }

            var planned = await admissionEmployment.PlanJobChangeAsync(
                new PlanPayrollJobChangeCommand(CurrentUser.TeamMemberId(User), id, requestId, jobTitle,
                    effectiveDate.Value), cancellationToken);
            return ReturnToEmployment(id, requestId, planned
                ? "Alteração de cargo prevista registrada."
                : "Essa alteração já está registrada.");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostConfirmJobChangeAsync(
        Guid id, Guid requestId, DateOnly? effectiveDate, int revision, string? reference, CancellationToken cancellationToken)
    {
        try
        {
            if (!ModelState.IsValid || effectiveDate is null || revision <= 0)
            {
                throw new DomainValidationException("Identifique a previsão que será confirmada.");
            }

            var confirmed = await admissionEmployment.ConfirmJobChangeAsync(
                new ConfirmPayrollJobChangeCommand(CurrentUser.TeamMemberId(User), id, requestId, effectiveDate.Value,
                    revision, reference), cancellationToken);
            return ReturnToEmployment(id, requestId, confirmed
                ? "Confirmação da alteração registrada."
                : "Essa alteração já está confirmada.");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostCancelJobChangeAsync(
        Guid id, Guid requestId, DateOnly? effectiveDate, int revision, string? reason, CancellationToken cancellationToken)
    {
        try
        {
            if (!ModelState.IsValid || effectiveDate is null || revision <= 0)
            {
                throw new DomainValidationException("Identifique a previsão que será cancelada.");
            }

            var cancelled = await admissionEmployment.CancelJobChangeAsync(
                new CancelPayrollJobChangeCommand(CurrentUser.TeamMemberId(User), id, requestId, effectiveDate.Value,
                    revision, reason), cancellationToken);
            return ReturnToEmployment(id, requestId, cancelled
                ? "Previsão de troca de cargo cancelada."
                : "Essa previsão já está cancelada.");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostPlanVacationAsync(
        Guid id, Guid requestId, DateOnly? startDate, DateOnly? endDate, CancellationToken cancellationToken)
    {
        try
        {
            if (!ModelState.IsValid || startDate is null || endDate is null)
            {
                throw new DomainValidationException("Informe as datas de início e fim das férias.");
            }

            var planned = await admissionEmployment.PlanVacationAsync(
                new PlanPayrollVacationCommand(CurrentUser.TeamMemberId(User), id, requestId, startDate.Value, endDate.Value),
                cancellationToken);
            return ReturnToEmployment(id, requestId, planned
                ? "Planejamento de férias registrado."
                : "Este período de férias já está no planejamento.");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostConfirmVacationAsync(
        Guid id, Guid requestId, Guid vacationId, string? reference, CancellationToken cancellationToken)
    {
        try
        {
            if (!ModelState.IsValid || vacationId == Guid.Empty)
            {
                throw new DomainValidationException("Identifique o planejamento de férias que será confirmado.");
            }

            var confirmed = await admissionEmployment.ConfirmVacationAsync(
                new ConfirmPayrollVacationCommand(CurrentUser.TeamMemberId(User), id, requestId, vacationId, reference),
                cancellationToken);
            return ReturnToEmployment(id, requestId, confirmed
                ? "Confirmação de férias registrada."
                : "Este período de férias já está confirmado.");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostCancelVacationAsync(
        Guid id, Guid requestId, Guid vacationId, string? reason, CancellationToken cancellationToken)
    {
        try
        {
            if (!ModelState.IsValid || vacationId == Guid.Empty)
            {
                throw new DomainValidationException("Identifique o planejamento de férias que será cancelado.");
            }

            var cancelled = await admissionEmployment.CancelVacationAsync(
                new CancelPayrollVacationCommand(CurrentUser.TeamMemberId(User), id, requestId, vacationId, reason),
                cancellationToken);
            return ReturnToEmployment(id, requestId, cancelled
                ? "Planejamento de férias cancelado."
                : "Este planejamento já está cancelado.");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostRecordTerminationAsync(
        Guid id, Guid requestId, DateOnly? lastDay, string? reference, CancellationToken cancellationToken)
    {
        try
        {
            if (!ModelState.IsValid || lastDay is null)
                throw new DomainValidationException("Informe o último dia do vínculo.");

            var recorded = await admissionEmployment.RecordTerminationAsync(
                new RecordPayrollTerminationCommand(CurrentUser.TeamMemberId(User), id, requestId, lastDay.Value, reference),
                cancellationToken);
            return ReturnToEmployment(id, requestId, recorded
                ? "Desligamento registrado."
                : "Este desligamento já está registrado.");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public string FormatDateTime(DateTimeOffset value) => OfficeTimeZoneResolver.Format(value, OfficeTimeZone);

    public string? TakeEmploymentNotice(Guid requestId) => TempData[$"PayrollJobChange:{requestId}"] as string;

    private IActionResult ReturnToEmployment(Guid id, Guid requestId, string notice)
    {
        TempData[$"PayrollJobChange:{requestId}"] = notice;
        return RedirectToPage(pageName: null, pageHandler: null,
            routeValues: new { id, trabalhador = WorkerId, entregaPendente = PendingReceiptsFilter },
            fragment: $"payroll-employment-{requestId}");
    }

    private async Task LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        var actorId = CurrentUser.TeamMemberId(User);
        Client = await getClient.HandleAsync(actorId, id, cancellationToken);
        Workspace = await admissionEmployment.ReadAsync(actorId, id, cancellationToken);
        JobChanges = await admissionEmployment.ListJobChangesAsync(actorId, id, cancellationToken);
        Vacations = await admissionEmployment.ListVacationsAsync(actorId, id, cancellationToken);
        OfficeTimeZone = await timeZoneResolver.ResolveForClientAsync(id, cancellationToken);
    }
}
