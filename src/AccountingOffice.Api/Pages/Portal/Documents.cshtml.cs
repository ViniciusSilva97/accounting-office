using System.ComponentModel.DataAnnotations;
using AccountingOffice.Application.Documents;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.ServiceRequests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Portal;

[Authorize(Policy = "ClientPortal")]
public sealed class DocumentsModel(
    ListPortalDocumentsHandler listDocuments,
    UploadPortalDocumentHandler uploadDocument,
    DownloadClientDocumentHandler downloadDocument,
    ListPortalServiceRequestsHandler listRequests) : PageModel
{
    [BindProperty]
    public UploadInput Input { get; set; } = new();

    public IReadOnlyList<ClientDocumentSnapshot> Documents { get; private set; } = [];
    public IReadOnlyList<ServiceRequestSnapshot> Requests { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken cancellationToken) =>
        await LoadAsync(cancellationToken);

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        var file = Input.File;
        if (!ModelState.IsValid || file is null)
        {
            if (file is null)
            {
                ModelState.AddModelError("Input.File", "Selecione um arquivo.");
            }

            await LoadAsync(cancellationToken);
            return Page();
        }

        try
        {
            await using var content = file.OpenReadStream();
            await uploadDocument.HandleAsync(
                new UploadPortalDocumentCommand(
                    CurrentUser.ClientId(User),
                    CurrentUser.ClientContactId(User),
                    Input.Title,
                    Input.Category,
                    Input.Competence,
                    new ClientDocumentUpload(
                        content,
                        file.FileName,
                        file.ContentType)),
                cancellationToken);
            TempData["Notice"] = "Documento enviado ao escritório.";
            return RedirectToPage();
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnGetDownloadAsync(
        Guid documentId,
        Guid versionId,
        CancellationToken cancellationToken)
    {
        var download = await downloadDocument.HandlePortalAsync(
            CurrentUser.ClientId(User),
            CurrentUser.ClientContactId(User),
            documentId,
            versionId,
            cancellationToken);
        return File(download.Content, download.ContentType, download.FileName);
    }

    public string CategoryLabel(ClientDocumentCategory category) => category switch
    {
        ClientDocumentCategory.Other => "Outro",
        ClientDocumentCategory.Corporate => "Societário",
        ClientDocumentCategory.Accounting => "Contábil",
        ClientDocumentCategory.Fiscal => "Fiscal",
        ClientDocumentCategory.Payroll => "Departamento pessoal",
        ClientDocumentCategory.Financial => "Financeiro",
        _ => category.ToString(),
    };

    public string StatusLabel(ClientDocumentStatus status) => status switch
    {
        ClientDocumentStatus.Received => "Recebido",
        ClientDocumentStatus.UnderReview => "Em conferência",
        ClientDocumentStatus.ReadyForDelivery => "Análise concluída",
        ClientDocumentStatus.Delivered => "Entregue",
        _ => status.ToString(),
    };

    public string RequestStatusLabel(ServiceRequestStatus status) => status switch
    {
        ServiceRequestStatus.Open => "Aberta",
        ServiceRequestStatus.InProgress => "Em andamento",
        ServiceRequestStatus.WaitingClient => "Aguardando cliente",
        ServiceRequestStatus.Resolved => "Resolvida",
        ServiceRequestStatus.Cancelled => "Cancelada",
        _ => status.ToString(),
    };

    public IReadOnlyList<ServiceRequestSnapshot> RelatedRequests(Guid documentId) =>
        Requests
            .Where(request => request.DocumentLinks.Any(
                link => link.DocumentId == documentId && link.UnlinkedAt is null))
            .ToArray();

    public string SizeLabel(long bytes) => bytes >= 1024 * 1024
        ? $"{bytes / 1024d / 1024d:N1} MB"
        : $"{Math.Max(1, bytes / 1024d):N0} KB";

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        Documents = await listDocuments.HandleAsync(
            CurrentUser.ClientId(User),
            CurrentUser.ClientContactId(User),
            cancellationToken);
        Requests = await listRequests.HandleAsync(
            CurrentUser.ClientId(User),
            CurrentUser.ClientContactId(User),
            cancellationToken);
    }

    public sealed class UploadInput
    {
        [Required(ErrorMessage = "Informe um título.")]
        [StringLength(180)]
        public string Title { get; set; } = string.Empty;

        public ClientDocumentCategory Category { get; set; } = ClientDocumentCategory.Other;

        [DataType(DataType.Date)]
        public DateOnly? Competence { get; set; }

        public IFormFile? File { get; set; }
    }
}
