using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Documents;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.ServiceRequests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
public sealed class DocumentsModel(
    GetClientHandler getClient,
    ListClientDocumentsHandler listDocuments,
    ClassifyClientDocumentHandler classifyDocument,
    CompleteClientDocumentReviewHandler completeReview,
    UploadOfficeDocumentVersionHandler uploadVersion,
    DeliverClientDocumentHandler deliverDocument,
    DownloadClientDocumentHandler downloadDocument,
    ListClientServiceRequestsHandler listRequests) : PageModel
{
    public ClientSnapshot Client { get; private set; } = null!;
    public IReadOnlyList<ClientDocumentSnapshot> Documents { get; private set; } = [];
    public IReadOnlyList<ServiceRequestSnapshot> Requests { get; private set; } = [];
    public bool CanChange => !User.IsInRole(TeamRole.Viewer.ToString());

    public async Task OnGetAsync(Guid id, CancellationToken cancellationToken) =>
        await LoadAsync(id, cancellationToken);

    public async Task<IActionResult> OnPostClassifyAsync(
        Guid id,
        Guid documentId,
        string title,
        ClientDocumentCategory category,
        DateOnly? competence,
        CancellationToken cancellationToken)
    {
        try
        {
            await classifyDocument.HandleAsync(
                new ClassifyClientDocumentCommand(
                    CurrentUser.TeamMemberId(User),
                    id,
                    documentId,
                    title,
                    category,
                    competence),
                cancellationToken);
            TempData["Notice"] = "Documento classificado.";
            return RedirectToPage(new { id });
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostVersionAsync(
        Guid id,
        Guid documentId,
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (file is null)
        {
            ModelState.AddModelError(string.Empty, "Selecione o arquivo da nova versão.");
            await LoadAsync(id, cancellationToken);
            return Page();
        }

        try
        {
            await using var content = file.OpenReadStream();
            await uploadVersion.HandleAsync(
                new UploadOfficeDocumentVersionCommand(
                    CurrentUser.TeamMemberId(User),
                    id,
                    documentId,
                    new ClientDocumentUpload(content, file.FileName, file.ContentType)),
                cancellationToken);
            TempData["Notice"] = "Nova versão armazenada para conferência.";
            return RedirectToPage(new { id });
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostDeliverAsync(
        Guid id,
        Guid documentId,
        CancellationToken cancellationToken)
    {
        try
        {
            await deliverDocument.HandleAsync(
                new DeliverClientDocumentCommand(
                    CurrentUser.TeamMemberId(User),
                    id,
                    documentId),
                cancellationToken);
            TempData["Notice"] = "Versão mais recente entregue ao cliente.";
            return RedirectToPage(new { id });
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostCompleteReviewAsync(
        Guid id,
        Guid documentId,
        CancellationToken cancellationToken)
    {
        try
        {
            await completeReview.HandleAsync(
                new CompleteClientDocumentReviewCommand(
                    CurrentUser.TeamMemberId(User),
                    id,
                    documentId),
                cancellationToken);
            TempData["Notice"] = "Análise concluída. O documento está pronto para entrega.";
            return RedirectToPage(new { id });
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnGetDownloadAsync(
        Guid id,
        Guid documentId,
        Guid versionId,
        CancellationToken cancellationToken)
    {
        var download = await downloadDocument.HandleOfficeAsync(
            CurrentUser.TeamMemberId(User),
            id,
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

    public string ActivityLabel(ClientDocumentActivityType type) => type switch
    {
        ClientDocumentActivityType.Uploaded => "Documento recebido",
        ClientDocumentActivityType.VersionAdded => "Nova versão adicionada",
        ClientDocumentActivityType.Classified => "Classificação atualizada",
        ClientDocumentActivityType.ReviewCompleted => "Análise concluída",
        ClientDocumentActivityType.Delivered => "Versão entregue",
        _ => type.ToString(),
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

    private async Task LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        var actorId = CurrentUser.TeamMemberId(User);
        Client = await getClient.HandleAsync(actorId, id, cancellationToken);
        Documents = await listDocuments.HandleAsync(actorId, id, cancellationToken);
        Requests = await listRequests.HandleAsync(actorId, id, cancellationToken);
    }

}
