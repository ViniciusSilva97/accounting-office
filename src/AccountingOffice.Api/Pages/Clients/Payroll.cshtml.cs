using AccountingOffice.Application.Clients;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PayrollModel(GetClientHandler getClient, IAdmissionEmploymentService admissionEmployment) : PageModel
{
    public ClientSnapshot Client { get; private set; } = null!;
    public AdmissionEmploymentWorkspace Workspace { get; private set; } = null!;
    public IReadOnlyList<PayrollJobChangeSnapshot> JobChanges { get; private set; } = [];
    public bool CanChange => !User.IsInRole(TeamRole.Viewer.ToString());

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
            TempData[$"PayrollJobChange:{requestId}"] = planned
                ? "Alteração de cargo prevista registrada."
                : "Essa alteração já está registrada.";
            return RedirectToPage(pageName: null, pageHandler: null, routeValues: new { id },
                fragment: $"payroll-employment-{requestId}");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public string? TakeJobChangeNotice(Guid requestId) => TempData[$"PayrollJobChange:{requestId}"] as string;

    private async Task LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        var actorId = CurrentUser.TeamMemberId(User);
        Client = await getClient.HandleAsync(actorId, id, cancellationToken);
        Workspace = await admissionEmployment.ReadAsync(actorId, id, cancellationToken);
        JobChanges = await admissionEmployment.ListJobChangesAsync(actorId, id, cancellationToken);
    }
}
