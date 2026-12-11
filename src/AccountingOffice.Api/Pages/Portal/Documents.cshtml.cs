using System.ComponentModel.DataAnnotations;
using AccountingOffice.Api.Security;
using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Application.Documents;
using AccountingOffice.Application.Offices;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Application.UnifiedFiles;
using AccountingOffice.Domain.BusinessFiles;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.ServiceRequests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Portal;

[Authorize(Policy = "ClientPortal")]
[RequestSizeLimit(55 * 1024 * 1024)]
[RequestFormLimits(MultipartBodyLengthLimit = 55 * 1024 * 1024)]
public sealed class DocumentsModel(
    ListPortalDocumentsHandler listDocuments,
    DownloadClientDocumentHandler downloadDocument,
    ListPortalServiceRequestsHandler listRequests,
    ListBusinessFilesHandler listBusinessFiles,
    UnifiedFileIntakeHandler intake,
    QueueBusinessFileBatchHandler batchIntake,
    DownloadBusinessFileHandler downloadBusinessFile,
    OfficeTimeZoneResolver timeZoneResolver,
    PortalFileAccess filesAccess) : PageModel
{
    [BindProperty]
    public UploadInput Input { get; set; } = new();

    [BindProperty]
    public List<IFormFile> BatchFiles { get; set; } = [];

    public bool CanUploadFiles { get; private set; }
    public IReadOnlyList<ClientDocumentSnapshot> Documents { get; private set; } = [];
    public IReadOnlyList<ServiceRequestSnapshot> Requests { get; private set; } = [];
    public IReadOnlyList<BusinessFileSnapshot> BusinessFiles { get; private set; } = [];
    public IReadOnlyList<PortalFileItem> Files { get; private set; } = [];
    public TimeZoneInfo OfficeTimeZone { get; private set; } = TimeZoneInfo.Utc;

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        await filesAccess.RequireReadingAsync(User, cancellationToken);
        await LoadAsync(cancellationToken);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        await filesAccess.RequireUploadAsync(User, cancellationToken);
        var file = Input.File;
        if (file is null)
        {
            ModelState.AddModelError("Input.File", "Selecione um arquivo.");
        }

        if (!ModelState.IsValid || file is null)
        {
            await LoadAsync(cancellationToken);
            return Page();
        }

        try
        {
            await using var content = file.OpenReadStream();
            var result = await intake.HandlePortalAsync(
                new UploadPortalUnifiedFileCommand(
                    CurrentUser.ClientId(User),
                    CurrentUser.ClientContactId(User),
                    Input.Title,
                    Input.Category,
                    Input.Competence,
                    new UnifiedFileUpload(content, file.FileName, file.ContentType)),
                cancellationToken);
            TempData["Notice"] = Notice(result);
            return RedirectToPage();
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostBatchUploadAsync(
        CancellationToken cancellationToken)
    {
        await filesAccess.RequireUploadAsync(User, cancellationToken);
        if (BatchFiles.Count == 0)
        {
            ModelState.AddModelError(nameof(BatchFiles), "Selecione pelo menos um arquivo.");
        }

        if (!ModelState.IsValid)
        {
            await LoadAsync(cancellationToken);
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
            var result = await batchIntake.HandlePortalAsync(
                new QueuePortalBusinessFileBatchCommand(
                    CurrentUser.ClientId(User),
                    CurrentUser.ClientContactId(User),
                    uploads),
                cancellationToken);
            TempData["Notice"] = BatchNotice(result);
            return RedirectToPage();
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(cancellationToken);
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

    public async Task<IActionResult> OnGetBusinessFileDownloadAsync(
        Guid fileId,
        CancellationToken cancellationToken)
    {
        await filesAccess.RequireReadingAsync(User, cancellationToken);
        var download = await downloadBusinessFile.HandlePortalAsync(
            CurrentUser.ClientId(User),
            CurrentUser.ClientContactId(User),
            fileId,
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

    public string BusinessFileStatusLabel(BusinessFileStatus status) => status switch
    {
        BusinessFileStatus.Received => "Recebido",
        BusinessFileStatus.Queued => "Na fila",
        BusinessFileStatus.Processing => "Em processamento",
        BusinessFileStatus.Completed => "Analisado",
        BusinessFileStatus.Unsupported => "Recebido sem análise automática",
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

    private static string Notice(UnifiedFileIntakeResult result)
    {
        if (result.WasDuplicate)
        {
            return "Este arquivo já havia sido enviado. O registro original foi mantido sem criar duplicidade.";
        }

        if (result.Kind == UnifiedFileKind.Document)
        {
            return "Documento enviado ao escritório.";
        }

        return result.BusinessFile!.Status switch
        {
            BusinessFileStatus.Completed => "Arquivo recebido e analisado.",
            BusinessFileStatus.Unsupported =>
                "Arquivo recebido; o formato ainda não possui análise automática.",
            BusinessFileStatus.Failed =>
                "Arquivo preservado, mas a análise segura encontrou uma falha.",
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

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        CanUploadFiles = await filesAccess.CanUploadAsync(User, cancellationToken);
        var clientId = CurrentUser.ClientId(User);
        var contactId = CurrentUser.ClientContactId(User);
        OfficeTimeZone = await timeZoneResolver.ResolveForClientAsync(clientId, cancellationToken);
        Documents = await listDocuments.HandleAsync(clientId, contactId, cancellationToken);
        Requests = await listRequests.HandleAsync(clientId, contactId, cancellationToken);
        BusinessFiles = await listBusinessFiles.HandlePortalAsync(
            clientId,
            contactId,
            cancellationToken);
        Files = Documents
            .Select(document => new PortalFileItem(
                document.CreatedAt,
                document,
                null))
            .Concat(
                BusinessFiles.Select(file => new PortalFileItem(
                    file.CreatedAt,
                    null,
                    file)))
            .OrderByDescending(item => item.CreatedAt)
            .ToArray();
    }

    public sealed class UploadInput
    {
        [StringLength(180)]
        public string? Title { get; set; }

        public ClientDocumentCategory Category { get; set; } = ClientDocumentCategory.Other;

        [DataType(DataType.Date)]
        public DateOnly? Competence { get; set; }

        public IFormFile? File { get; set; }
    }

    public sealed record PortalFileItem(
        DateTimeOffset CreatedAt,
        ClientDocumentSnapshot? Document,
        BusinessFileSnapshot? BusinessFile);
}

