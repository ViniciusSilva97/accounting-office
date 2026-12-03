using System.ComponentModel.DataAnnotations;
using System.Globalization;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.ServiceRequests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Portal;

[Authorize(Policy = "ClientPortal")]
public sealed class AdmissionModel(OpenServiceRequestHandler openRequest) : PageModel
{
    [BindProperty, Required(ErrorMessage = "Informe o nome do trabalhador.")]
    [StringLength(180, ErrorMessage = "Use até 180 caracteres para o nome.")]
    public string WorkerName { get; set; } = string.Empty;

    [BindProperty, Required(ErrorMessage = "Informe o cargo previsto.")]
    [StringLength(150, ErrorMessage = "Use até 150 caracteres para o cargo.")]
    public string JobTitle { get; set; } = string.Empty;

    [BindProperty, Required(ErrorMessage = "Informe a data prevista de início.")]
    public DateOnly? StartDate { get; set; }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || StartDate is not { } date)
            return Page();

        var role = JobTitle.Trim();
        var formattedDate = date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var description = $"Trabalhador: {WorkerName.Trim()}\nCargo previsto: {role}\nData prevista de início: {formattedDate}";
        ServiceRequestSnapshot request;
        try
        {
            request = await openRequest.HandleAsync(new OpenServiceRequestCommand(
                CurrentUser.ClientId(User), CurrentUser.ClientContactId(User),
                ServiceRequestType.Payroll, ServiceRequestPriority.Normal,
                $"Admissão — {role}", description, ServiceRequestKind.PayrollAdmission), cancellationToken);
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return Page();
        }

        TempData["Notice"] = "Solicitação de admissão enviada ao escritório.";
        return RedirectToPage(
            "/Portal/Requests", pageHandler: null, routeValues: null, fragment: $"request-{request.Id}");
    }
}
