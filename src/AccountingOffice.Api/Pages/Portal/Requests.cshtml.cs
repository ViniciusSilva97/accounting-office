using System.ComponentModel.DataAnnotations;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.ServiceRequests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Portal;

[Authorize(Policy = "ClientPortal")]
public sealed class RequestsModel(
    ListPortalServiceRequestsHandler listRequests,
    OpenServiceRequestHandler openRequest) : PageModel
{
    [BindProperty]
    public RequestInput Input { get; set; } = new();

    public IReadOnlyList<ServiceRequestSnapshot> Requests { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        await LoadAsync(cancellationToken);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            await LoadAsync(cancellationToken);
            return Page();
        }

        try
        {
            await openRequest.HandleAsync(
                new OpenServiceRequestCommand(
                    CurrentUser.ClientId(User),
                    CurrentUser.ClientContactId(User),
                    Input.Type,
                    Input.Priority,
                    Input.Title,
                    Input.Description),
                cancellationToken);
            TempData["Notice"] = "Solicitação enviada ao escritório.";
            return RedirectToPage();
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(cancellationToken);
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

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        Requests = await listRequests.HandleAsync(
            CurrentUser.ClientId(User),
            CurrentUser.ClientContactId(User),
            cancellationToken);
    }

    public sealed class RequestInput
    {
        public ServiceRequestType Type { get; set; } = ServiceRequestType.General;

        public ServiceRequestPriority Priority { get; set; } = ServiceRequestPriority.Normal;

        [Required(ErrorMessage = "Informe um título.")]
        [StringLength(180)]
        public string Title { get; set; } = string.Empty;

        [Required(ErrorMessage = "Descreva sua solicitação.")]
        [StringLength(4000)]
        public string Description { get; set; } = string.Empty;
    }
}
