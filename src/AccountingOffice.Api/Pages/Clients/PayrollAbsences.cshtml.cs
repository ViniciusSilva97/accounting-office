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
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PayrollAbsencesModel(GetClientHandler getClient, IAdmissionEmploymentService admissionEmployment) : PageModel
{
    public ClientSnapshot Client { get; private set; } = null!;
    public PayrollEmploymentSnapshot Employment { get; private set; } = null!;
    public IReadOnlyList<PayrollAbsenceSnapshot> Absences { get; private set; } = [];
    public bool CanRecord => !User.IsInRole(TeamRole.Viewer.ToString())
        && Employment.ExternalStatus == ExternalAdmissionStatus.Accepted
        && Employment.TerminationDate is null;

    public Task<IActionResult> OnGetAsync(Guid id, Guid requestId, CancellationToken cancellationToken) =>
        LoadPageAsync(id, requestId, cancellationToken);

    public async Task<IActionResult> OnPostStartAsync(
        Guid id, Guid requestId, DateOnly? startDate, CancellationToken cancellationToken)
    {
        try
        {
            if (!ModelState.IsValid || startDate is null)
            {
                throw new DomainValidationException("Informe a data de início do afastamento.");
            }

            var started = await admissionEmployment.StartAbsenceAsync(
                new StartPayrollAbsenceCommand(CurrentUser.TeamMemberId(User), id, requestId, startDate.Value), cancellationToken);
            TempData[$"PayrollAbsenceNotice:{requestId}"] = started ? "Afastamento registrado." : "Já existe um afastamento com esse início.";
            return RedirectToPage(new { id, requestId });
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return await LoadPageAsync(id, requestId, cancellationToken);
        }
    }

    public async Task<IActionResult> OnPostCloseAsync(
        Guid id, Guid requestId, Guid absenceId, DateOnly? lastDay, CancellationToken cancellationToken)
    {
        try
        {
            if (!ModelState.IsValid || absenceId == Guid.Empty || lastDay is null)
            {
                throw new DomainValidationException("Informe o último dia do afastamento.");
            }

            var closed = await admissionEmployment.CloseAbsenceAsync(
                new ClosePayrollAbsenceCommand(CurrentUser.TeamMemberId(User), id, requestId, absenceId, lastDay.Value),
                cancellationToken);
            TempData[$"PayrollAbsenceNotice:{requestId}"] = closed ? "Encerramento registrado." : "O afastamento já estava encerrado nessa data.";
            return RedirectToPage(new { id, requestId });
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return await LoadPageAsync(id, requestId, cancellationToken);
        }
    }

    public string? TakeNotice() => TempData[$"PayrollAbsenceNotice:{Employment.RequestId}"] as string;

    private async Task<IActionResult> LoadPageAsync(Guid id, Guid requestId, CancellationToken cancellationToken)
    {
        var actorId = CurrentUser.TeamMemberId(User);
        Client = await getClient.HandleAsync(actorId, id, cancellationToken);
        var workspace = await admissionEmployment.ReadAsync(actorId, id, cancellationToken);
        if (!workspace.ByRequest.TryGetValue(requestId, out var employment)
            || employment.ExternalStatus != ExternalAdmissionStatus.Accepted)
        {
            return NotFound();
        }

        Employment = employment;
        Absences = await admissionEmployment.ListAbsencesAsync(actorId, id, requestId, cancellationToken);
        return Page();
    }
}
