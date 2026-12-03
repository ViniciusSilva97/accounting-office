using System.ComponentModel.DataAnnotations;
using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Documents;
using AccountingOffice.Application.Offices;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Application.UnifiedFiles;
using AccountingOffice.Domain.BusinessFiles;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.ServiceRequests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[RequestSizeLimit(55 * 1024 * 1024)]
[RequestFormLimits(MultipartBodyLengthLimit = 55 * 1024 * 1024)]
public sealed class DocumentsModel(
    GetClientHandler getClient,
    ListClientDocumentsHandler listDocuments,
    ClassifyClientDocumentHandler classifyDocument,
    CompleteClientDocumentReviewHandler completeReview,
    UploadOfficeDocumentVersionHandler uploadVersion,
    DeliverClientDocumentHandler deliverDocument,
    DownloadClientDocumentHandler downloadDocument,
    ListClientServiceRequestsHandler listRequests,
    ListBusinessFilesHandler listBusinessFiles,
    UnifiedFileIntakeHandler intake,
    QueueBusinessFileBatchHandler batchIntake,
    DownloadBusinessFileHandler downloadBusinessFile,
    ReanalyzeBusinessFileHandler reanalyzeBusinessFile,
    OfficeTimeZoneResolver timeZoneResolver) : PageModel
{
    [BindProperty]
    public UnifiedUploadInput Upload { get; set; } = new();

    [BindProperty]
    public List<IFormFile> BatchFiles { get; set; } = [];

    public ClientSnapshot Client { get; private set; } = null!;
    public IReadOnlyList<ClientDocumentSnapshot> Documents { get; private set; } = [];
    public IReadOnlyList<ServiceRequestSnapshot> Requests { get; private set; } = [];
    public IReadOnlyList<BusinessFileSnapshot> BusinessFiles { get; private set; } = [];
    public IReadOnlyList<OfficeFileItem> Files { get; private set; } = [];
    public TimeZoneInfo OfficeTimeZone { get; private set; } = TimeZoneInfo.Utc;
    public bool CanChange => !User.IsInRole(TeamRole.Viewer.ToString());

    public async Task OnGetAsync(Guid id, CancellationToken cancellationToken) =>
        await LoadAsync(id, cancellationToken);

    public async Task<IActionResult> OnPostUnifiedUploadAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var file = Upload.File;
        if (file is null)
        {
            ModelState.AddModelError("Upload.File", "Selecione um arquivo.");
        }

        if (!ModelState.IsValid || file is null)
        {
            await LoadAsync(id, cancellationToken);
            return Page();
        }

        try
        {
            await using var content = file.OpenReadStream();
            var result = await intake.HandleOfficeAsync(
                new UploadOfficeUnifiedFileCommand(
                    CurrentUser.TeamMemberId(User),
                    id,
                    Upload.Title,
                    Upload.Category,
                    Upload.Competence,
                    new UnifiedFileUpload(content, file.FileName, file.ContentType)),
                cancellationToken);
            var fileId = result.Document?.Id ?? result.BusinessFile!.Id;
            var fragment = result.Kind == UnifiedFileKind.Document
                ? $"document-{fileId}"
                : $"business-file-{fileId}";
            TempData[$"OfficeFileUploadNotice:{fileId}"] = Notice(result);
            return RedirectToPage(pageName: null, pageHandler: null, routeValues: new { id }, fragment: fragment);
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostBatchUploadAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (BatchFiles.Count == 0)
        {
            ModelState.AddModelError(nameof(BatchFiles), "Selecione pelo menos um arquivo.");
        }

        if (!ModelState.IsValid)
        {
            await LoadAsync(id, cancellationToken);
            return Page();
        }

        var streams = new List<Stream>(BatchFiles.Count);
        try
        {
            var uploads = BatchFiles.Select(file =>
            {
                var content = file.OpenReadStream();
                streams.Add(content);
                return new BusinessFileBatchUpload(
                    new BusinessFileUpload(content, file.FileName, file.ContentType),
                    file.Length);
            }).ToArray();
            var result = await batchIntake.HandleOfficeAsync(
                new QueueOfficeBusinessFileBatchCommand(
                    CurrentUser.TeamMemberId(User),
                    id,
                    uploads),
                cancellationToken);
            TempData["Notice"] = BatchNotice(result);
            return RedirectToPage(new { id });
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
        finally
        {
            foreach (var stream in streams)
            {
                await stream.DisposeAsync();
            }
        }
    }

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
            return RedirectToPage(pageName: null, pageHandler: null, routeValues: new { id }, fragment: $"document-{documentId}");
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
            return RedirectToPage(pageName: null, pageHandler: null, routeValues: new { id }, fragment: $"document-{documentId}");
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
            return RedirectToPage(pageName: null, pageHandler: null, routeValues: new { id }, fragment: $"document-{documentId}");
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
            return RedirectToPage(pageName: null, pageHandler: null, routeValues: new { id }, fragment: $"document-{documentId}");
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

    public async Task<IActionResult> OnGetBusinessFileDownloadAsync(
        Guid id,
        Guid fileId,
        CancellationToken cancellationToken)
    {
        var download = await downloadBusinessFile.HandleAsync(
            CurrentUser.TeamMemberId(User),
            id,
            fileId,
            cancellationToken);
        return File(download.Content, download.ContentType, download.FileName);
    }

    public async Task<IActionResult> OnPostBusinessFileReanalyzeAsync(
        Guid id,
        Guid fileId,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await reanalyzeBusinessFile.HandleAsync(
                new ReanalyzeBusinessFileCommand(
                    CurrentUser.TeamMemberId(User),
                    id,
                    fileId),
                cancellationToken);
            TempData["Notice"] = result.Status switch
            {
                BusinessFileStatus.Completed => "Nova análise concluída e adicionada ao histórico.",
                BusinessFileStatus.Unsupported =>
                    "Nova análise concluída; o formato ainda não possui adaptador.",
                BusinessFileStatus.Failed =>
                    "Nova análise registrada com uma falha controlada.",
                _ => "Nova análise solicitada.",
            };
            return RedirectToPage(new { id });
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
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

    public string BusinessFileStatusLabel(BusinessFileStatus status) => status switch
    {
        BusinessFileStatus.Received => "Recebido",
        BusinessFileStatus.Queued => "Na fila",
        BusinessFileStatus.Processing => "Em processamento",
        BusinessFileStatus.Completed => "Analisado",
        BusinessFileStatus.Unsupported => "Formato ainda não suportado",
        BusinessFileStatus.Failed => "Falha controlada",
        _ => status.ToString(),
    };

    public string AnalysisStatusLabel(BusinessFileAnalysisStatus status) => status switch
    {
        BusinessFileAnalysisStatus.Running => "Em processamento",
        BusinessFileAnalysisStatus.Succeeded => "Concluída",
        BusinessFileAnalysisStatus.Unsupported => "Formato não suportado",
        BusinessFileAnalysisStatus.Failed => "Falha controlada",
        _ => status.ToString(),
    };

    public bool CanReanalyze(BusinessFileStatus status) =>
        CanChange
        && status is BusinessFileStatus.Completed
            or BusinessFileStatus.Unsupported
            or BusinessFileStatus.Failed;

    public string SeverityLabel(BusinessFileFindingSeverity severity) => severity switch
    {
        BusinessFileFindingSeverity.Error => "Erro",
        BusinessFileFindingSeverity.Warning => "Aviso",
        BusinessFileFindingSeverity.Information => "Informação",
        BusinessFileFindingSeverity.Divergence => "Divergência",
        BusinessFileFindingSeverity.SuggestedCorrection => "Sugestão",
        _ => severity.ToString(),
    };

    public string FindingLabel(string code) => BusinessFilePresentation.FindingLabel(code);

    public string LocalDateTime(DateTimeOffset value) =>
        OfficeTimeZoneResolver.Format(value, OfficeTimeZone);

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

    public string? TakeUploadNotice(Guid fileId) => TempData[$"OfficeFileUploadNotice:{fileId}"] as string;

    private static string Notice(UnifiedFileIntakeResult result)
    {
        if (result.WasDuplicate)
        {
            return "Este arquivo já havia sido enviado. O registro original foi mantido sem criar duplicidade.";
        }

        if (result.Kind == UnifiedFileKind.Document)
        {
            return "Documento armazenado e disponibilizado ao cliente.";
        }

        return result.BusinessFile!.Status switch
        {
            BusinessFileStatus.Completed => "Arquivo recebido e analisado.",
            BusinessFileStatus.Unsupported =>
                "Arquivo preservado, mas o formato ainda não possui adaptador.",
            BusinessFileStatus.Failed =>
                "Arquivo preservado, porém a análise segura encontrou uma falha.",
            _ => "Arquivo recebido para processamento.",
        };
    }

    private static string BatchNotice(BusinessFileBatchResult result)
    {
        var summary = $"Lote recebido: {result.Queued} na fila, "
            + $"{result.Duplicates} duplicado(s) e {result.Rejected} rejeitado(s).";
        var failures = result.Items
            .Where(item => item.Failure is not null)
            .Take(3)
            .Select(item => $"{SafeFileName(item.FileName)}: {item.Failure}")
            .ToArray();
        return failures.Length == 0
            ? summary
            : $"{summary} {string.Join(" | ", failures)}";
    }

    private static string SafeFileName(string fileName) =>
        Path.GetFileName(fileName.Replace('\\', '/'));

    private async Task LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        var actorId = CurrentUser.TeamMemberId(User);
        Client = await getClient.HandleAsync(actorId, id, cancellationToken);
        OfficeTimeZone = await timeZoneResolver.ResolveForClientAsync(id, cancellationToken);
        Documents = await listDocuments.HandleAsync(actorId, id, cancellationToken);
        Requests = await listRequests.HandleAsync(actorId, id, cancellationToken);
        BusinessFiles = await listBusinessFiles.HandleAsync(actorId, id, cancellationToken);
        Files = Documents
            .Select(document => new OfficeFileItem(
                document.CreatedAt,
                document,
                null))
            .Concat(
                BusinessFiles.Select(file => new OfficeFileItem(
                    file.CreatedAt,
                    null,
                    file)))
            .OrderByDescending(item => item.CreatedAt)
            .ToArray();
    }

    public sealed class UnifiedUploadInput
    {
        [StringLength(180)]
        public string? Title { get; set; }

        public ClientDocumentCategory Category { get; set; } = ClientDocumentCategory.Other;

        [DataType(DataType.Date)]
        public DateOnly? Competence { get; set; }

        public IFormFile? File { get; set; }
    }

    public sealed record OfficeFileItem(
        DateTimeOffset CreatedAt,
        ClientDocumentSnapshot? Document,
        BusinessFileSnapshot? BusinessFile);
}

