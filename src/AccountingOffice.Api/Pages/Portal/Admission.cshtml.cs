using System.ComponentModel.DataAnnotations;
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

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken) =>
        await openRequest.IsEnabledAsync(CurrentUser.OfficeId(User), cancellationToken)
            ? Page()
            : StatusCode(StatusCodes.Status403Forbidden);

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!await openRequest.IsEnabledAsync(CurrentUser.OfficeId(User), cancellationToken))
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }

        if (!ModelState.IsValid || StartDate is not { } date)
            return Page();

        var data = new AdmissionIntakeData(WorkerName, JobTitle, date).ToRequestData();
        ServiceRequestSnapshot request;
        try
        {
            request = await openRequest.HandleAsync(new OpenServiceRequestCommand(
                CurrentUser.ClientId(User), CurrentUser.ClientContactId(User),
                data.Type, data.Priority, data.Title, data.Description, data.Kind, data.Admission),
                cancellationToken);
        }
        catch (DomainException exception) when (exception is not DomainAuthorizationException)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return Page();
        }

        TempData["Notice"] = "Solicitação de admissão enviada ao escritório.";
        return RedirectToPage(
            "/Portal/Requests", pageHandler: null, routeValues: null, fragment: $"request-{request.Id}");
    }
}
