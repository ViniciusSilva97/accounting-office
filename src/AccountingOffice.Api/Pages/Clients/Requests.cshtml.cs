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
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None,
    VaryByHeader = "HX-Request, HX-Target, HX-History-Restore-Request")]
public sealed class RequestsModel(
    GetClientHandler getClient,
    ListClientServiceRequestsHandler listRequests,
    ListRequestMentionCandidatesHandler listMentionCandidates,
    TriageServiceRequestHandler triageRequest,
    AddOfficeRequestCommentHandler addComment,
    RequestServiceRequestApprovalHandler requestApproval,
    ListClientDocumentsHandler listDocuments,
    LinkRequestDocumentHandler linkDocument,
    UploadOfficeRequestDocumentHandler uploadDocument,
    IAdmissionReviewService admissionReview,
    IAdmissionEmploymentService admissionEmployment) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "admissoes")]
    public bool OnlyAdmissions { get; set; }

    [BindProperty(SupportsGet = true, Name = "origem")]
    public string? Origin { get; set; }

    [BindProperty(SupportsGet = true, Name = "entregaPendente")]
    public bool OnlyPendingReceiptDelivery { get; set; }

    public const string OfficeOrigin = "escritorio";
    public const string PortalOrigin = "portal";

    public string? OriginFilter => !OnlyPendingReceiptDelivery && Origin is (OfficeOrigin or PortalOrigin) ? Origin : null;
    public string? AdmissionsFilter => OnlyAdmissions || OriginFilter is not null || OnlyPendingReceiptDelivery ? "true" : null;
    public string? PendingReceiptFilter => OnlyPendingReceiptDelivery ? "true" : null;

    public ClientSnapshot Client { get; private set; } = null!;

    public IReadOnlyList<ServiceRequestSnapshot> Requests { get; private set; } = [];
    public AdmissionEmploymentWorkspace? Employments { get; private set; }
    public IReadOnlyList<ClientDocumentSnapshot> Documents { get; private set; } = [];
    public IReadOnlyList<RequestMentionCandidateSnapshot> MentionCandidates { get; private set; } = [];
    public IEnumerable<RequestMentionCandidateSnapshot> AvailableMentionCandidates =>
        MentionCandidates.Where(member => member.CanMention);

    public bool CanChange => !User.IsInRole(TeamRole.Viewer.ToString());

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken cancellationToken)
    {
        await LoadAsync(id, cancellationToken);
        return Request.Headers["HX-Request"] == "true"
            && Request.Headers["HX-Target"] == "office-request-results"
            && Request.Headers["HX-History-Restore-Request"] != "true"
            ? Partial("_RequestResults", this)
            : Page();
    }

    public async Task<IActionResult> OnPostRecordAdmissionReceiptAsync(
        Guid id, Guid requestId, Guid versionId, Guid? expectedVersionId, CancellationToken cancellationToken)
    {
        try
        {
            if (!ModelState.IsValid || versionId == Guid.Empty)
            {
                throw new DomainValidationException("Selecione a versão do comprovante.");
            }

            await admissionEmployment.RecordReceiptAsync(
                new AdmissionReceiptCommand(CurrentUser.TeamMemberId(User), id, requestId, versionId, expectedVersionId),
                cancellationToken);
            return RedirectToRequest(id, requestId, "Comprovante do retorno registrado.", keepPendingFilter: false);
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostRecordAdmissionReceiptDeliveryAsync(
        Guid id, Guid requestId, Guid versionId, string? recipient, DateOnly? deliveredOn,
        OfficeIntakeChannel? deliveryChannel, string? deliveryReference, CancellationToken cancellationToken)
    {
        try
        {
            if (!ModelState.IsValid || versionId == Guid.Empty || string.IsNullOrWhiteSpace(recipient)
                || deliveredOn is null || deliveryChannel is null)
            {
                throw new DomainValidationException("Informe a versão, quem recebeu o comprovante, a data e o canal da entrega.");
            }

            var saved = await admissionEmployment.RecordReceiptDeliveryAsync(
                new AdmissionReceiptDeliveryCommand(CurrentUser.TeamMemberId(User), id, requestId, versionId,
                    new AdmissionReceiptDeliveryData(recipient, deliveredOn.Value, deliveryChannel.Value, deliveryReference)),
                cancellationToken);
            return RedirectToRequest(id, requestId, saved
                ? "Entrega fora do portal registrada."
                : "A entrega desta versão já estava registrada.", keepPendingFilter: false);
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostRecordExternalAdmissionAsync(
        Guid id, Guid requestId, int? expectedVersion, ExternalAdmissionStatus? status,
        string? reference, CancellationToken cancellationToken)
    {
        try
        {
            if (!ModelState.IsValid || expectedVersion is null || status is null)
            {
                throw new DomainValidationException("Informe a etapa do processamento externo.");
            }

            await admissionEmployment.RecordExternalAsync(
                new AdmissionExternalCommand(CurrentUser.TeamMemberId(User), id, requestId, expectedVersion.Value,
                    status.Value, reference), cancellationToken);
            return RedirectToRequest(id, requestId, "Processamento externo atualizado.");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostRegisterEmploymentAsync(
        Guid id, Guid requestId, string? worker, CancellationToken cancellationToken)
    {
        try
        {
            Guid? workerId = null;
            if (worker != "new")
            {
                if (!Guid.TryParse(worker, out var selectedWorkerId) || selectedWorkerId == Guid.Empty)
                {
                    throw new DomainValidationException("Selecione um trabalhador ou escolha criar cadastro.");
                }

                workerId = selectedWorkerId;
            }

            var registered = await admissionEmployment.RegisterAsync(
                new AdmissionEmploymentCommand(CurrentUser.TeamMemberId(User), id, requestId, workerId),
                cancellationToken);
            return RedirectToRequest(id, requestId, registered
                ? "Vínculo previsto registrado."
                : "Esta solicitação já tem um vínculo registrado.");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostReviewAdmissionAsync(
        Guid id,
        Guid requestId,
        AdmissionChecklistItem item,
        bool? reviewed,
        CancellationToken cancellationToken)
    {
        try
        {
            if (!ModelState.IsValid || reviewed is null)
            {
                throw new DomainValidationException("Informe o item e o resultado da conferência.");
            }

            await admissionReview.SetAsync(
                new AdmissionReviewCommand(CurrentUser.TeamMemberId(User), id, requestId, item, reviewed.Value),
                cancellationToken);
            return RedirectToRequest(id, requestId, "Conferência do checklist salva.");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostTriageAsync(
        Guid id,
        Guid requestId,
        ServiceRequestStatus status,
        ServiceRequestPriority priority,
        DateOnly? dueDate,
        CancellationToken cancellationToken)
    {
        try
        {
            await triageRequest.HandleAsync(
                new TriageServiceRequestCommand(
                    CurrentUser.TeamMemberId(User),
                    id,
                    requestId,
                    status,
                    priority,
                    dueDate),
                cancellationToken);
            return RedirectToRequest(id, requestId, "Solicitação atualizada.",
                keepPendingFilter: status is not (ServiceRequestStatus.Resolved or ServiceRequestStatus.Cancelled));
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostCommentAsync(
        Guid id,
        Guid requestId,
        string message,
        Guid? mentionedTeamMemberId,
        CancellationToken cancellationToken)
    {
        try
        {
            await addComment.HandleAsync(
                new AddOfficeRequestCommentCommand(
                    CurrentUser.TeamMemberId(User),
                    id,
                    requestId,
                    message,
                    mentionedTeamMemberId),
                cancellationToken);
            var notice = mentionedTeamMemberId.HasValue
                ? "Comentário enviado e colega notificado."
                : "Comentário enviado ao cliente.";
            return RedirectToRequest(id, requestId, notice);
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostRequestApprovalAsync(
        Guid id,
        Guid requestId,
        string message,
        CancellationToken cancellationToken)
    {
        try
        {
            await requestApproval.HandleAsync(
                new RequestServiceRequestApprovalCommand(
                    CurrentUser.TeamMemberId(User),
                    id,
                    requestId,
                    message),
                cancellationToken);
            return RedirectToRequest(id, requestId, "Aprovação solicitada ao cliente.");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostRecordOfficeApprovalDecisionAsync(
        Guid id, Guid requestId, DateTimeOffset? expectedApproval, bool? approved, string? confirmedBy,
        DateOnly? confirmedOn, OfficeIntakeChannel? channel, string? evidenceReference, CancellationToken cancellationToken)
    {
        try
        {
            if (!ModelState.IsValid || expectedApproval is null || approved is null || confirmedOn is null
                || channel is null || string.IsNullOrWhiteSpace(confirmedBy))
            {
                throw new DomainValidationException("Informe a decisão, o nome de quem a comunicou, a data e o canal.");
            }

            await requestApproval.RecordOfficeDecisionAsync(new RecordOfficeApprovalDecisionCommand(
                CurrentUser.TeamMemberId(User), id, requestId, expectedApproval.Value, approved.Value,
                confirmedBy, confirmedOn.Value, channel.Value, evidenceReference), cancellationToken);
            return RedirectToRequest(id, requestId, "Decisão recebida fora do portal registrada.");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostLinkDocumentAsync(
        Guid id,
        Guid requestId,
        Guid documentId,
        ServiceRequestDocumentRole role,
        CancellationToken cancellationToken)
    {
        try
        {
            await linkDocument.LinkOfficeAsync(
                new LinkOfficeRequestDocumentCommand(
                    CurrentUser.TeamMemberId(User),
                    id,
                    requestId,
                    documentId,
                    role),
                cancellationToken);
            return RedirectToRequest(id, requestId, "Documento vinculado à solicitação.");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostUnlinkDocumentAsync(
        Guid id,
        Guid requestId,
        Guid documentId,
        CancellationToken cancellationToken)
    {
        try
        {
            await linkDocument.UnlinkOfficeAsync(
                new UnlinkOfficeRequestDocumentCommand(
                    CurrentUser.TeamMemberId(User),
                    id,
                    requestId,
                    documentId),
                cancellationToken);
            return RedirectToRequest(id, requestId, "Documento desvinculado. O histórico foi preservado.");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostUploadDocumentAsync(
        Guid id,
        Guid requestId,
        string title,
        ClientDocumentCategory category,
        DateOnly? competence,
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (file is null)
        {
            ModelState.AddModelError(string.Empty, "Selecione o arquivo que será enviado.");
            await LoadAsync(id, cancellationToken);
            return Page();
        }

        try
        {
            await using var content = file.OpenReadStream();
            await uploadDocument.HandleAsync(
                new UploadOfficeRequestDocumentCommand(
                    CurrentUser.TeamMemberId(User),
                    id,
                    requestId,
                    title,
                    category,
                    competence,
                    new ClientDocumentUpload(content, file.FileName, file.ContentType)),
                cancellationToken);
            return RedirectToRequest(id, requestId, "Documento entregue ao cliente e vinculado à solicitação.");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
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

    public string ApprovalLabel(ServiceRequestApprovalStatus status) => status switch
    {
        ServiceRequestApprovalStatus.NotRequested => "Não solicitada",
        ServiceRequestApprovalStatus.Pending => "Pendente do cliente",
        ServiceRequestApprovalStatus.Approved => "Aprovada",
        ServiceRequestApprovalStatus.Rejected => "Rejeitada",
        _ => status.ToString(),
    };

    public string ActivityLabel(ServiceRequestActivityType type) => type switch
    {
        ServiceRequestActivityType.Opened => "Solicitação aberta",
        ServiceRequestActivityType.Triaged => "Triagem atualizada",
        ServiceRequestActivityType.Commented => "Comentário",
        ServiceRequestActivityType.ApprovalRequested => "Aprovação solicitada",
        ServiceRequestActivityType.OfficeDecision => "Decisão recebida fora do portal",
        ServiceRequestActivityType.Approved => "Aprovação confirmada",
        ServiceRequestActivityType.Rejected => "Aprovação rejeitada",
        ServiceRequestActivityType.DocumentLinked => "Documento vinculado",
        ServiceRequestActivityType.DocumentUnlinked => "Documento desvinculado",
        ServiceRequestActivityType.AdmissionReviewed => "Conferência de admissão",
        ServiceRequestActivityType.EmploymentRecorded => "Vínculo previsto registrado",
        ServiceRequestActivityType.ExternalProcessing => "Processamento externo",
        ServiceRequestActivityType.AdmissionReceipt => "Comprovante do retorno",
        ServiceRequestActivityType.ReceiptHandedOff => "Entrega do comprovante fora do portal",
        _ => type.ToString(),
    };

    public string DocumentRoleLabel(ServiceRequestDocumentRole role) => role switch
    {
        ServiceRequestDocumentRole.Supporting => "Documento de apoio",
        ServiceRequestDocumentRole.Requested => "Documento solicitado",
        ServiceRequestDocumentRole.Deliverable => "Entrega do escritório",
        _ => role.ToString(),
    };

    public string DocumentStatusLabel(ClientDocumentStatus status) => status switch
    {
        ClientDocumentStatus.Received => "Recebido",
        ClientDocumentStatus.UnderReview => "Em análise",
        ClientDocumentStatus.ReadyForDelivery => "Análise concluída",
        ClientDocumentStatus.Delivered => "Entregue",
        _ => status.ToString(),
    };

    public ClientDocumentSnapshot? Document(Guid documentId) =>
        Documents.SingleOrDefault(document => document.Id == documentId);

    public static bool HasOutsideReceiptDelivery(ServiceRequestSnapshot request, Guid receiptVersionId) =>
        request.Activities.Any(activity => activity.Type == ServiceRequestActivityType.ReceiptHandedOff
            && activity.RelatedDocumentVersionId == receiptVersionId);

    private bool HasPendingReceiptDelivery(ServiceRequestSnapshot request)
    {
        if (request.Status is ServiceRequestStatus.Resolved or ServiceRequestStatus.Cancelled
            || Employments?.ByRequest.GetValueOrDefault(request.Id) is not { ExternalStatus: ExternalAdmissionStatus.Accepted } employment)
        {
            return false;
        }

        if (employment.ReceiptVersionId is not { } versionId)
        {
            return true;
        }

        return !HasOutsideReceiptDelivery(request, versionId)
            && (employment.ReceiptDocumentId is not { } documentId || Document(documentId)?.DeliveredVersionId != versionId);
    }

    public string MentionedMemberName(Guid memberId) =>
        MentionCandidates.SingleOrDefault(member => member.Id == memberId)?.FullName
        ?? "Membro da equipe";

    public string? TakeNotice(Guid requestId) => TempData[$"OfficeRequestNotice:{requestId}"] as string;

    private IActionResult RedirectToRequest(Guid id, Guid requestId, string notice, bool keepPendingFilter = true)
    {
        TempData[$"OfficeRequestNotice:{requestId}"] = notice;
        var fragment = $"request-{requestId}";
        return RedirectToPage(pageName: null, pageHandler: null,
            routeValues: new
            {
                id,
                admissoes = AdmissionsFilter,
                origem = OriginFilter,
                entregaPendente = keepPendingFilter ? PendingReceiptFilter : null,
            }, fragment: fragment);
    }

    private async Task LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        var actorId = CurrentUser.TeamMemberId(User);
        Client = await getClient.HandleAsync(actorId, id, cancellationToken);
        var requests = await listRequests.HandleAsync(actorId, id, cancellationToken);
        Requests = AdmissionsFilter is null ? requests : requests.Where(request =>
            request.Kind == ServiceRequestKind.PayrollAdmission && (OriginFilter switch
            {
                OfficeOrigin => request.CreatedByOfficeMemberId is not null,
                PortalOrigin => request.CreatedByContactId is not null,
                _ => true,
            })).ToArray();
        if (Requests.Any(request => request.Admission is not null))
        {
            Employments = await admissionEmployment.ReadAsync(actorId, id, cancellationToken);
        }
        Documents = await listDocuments.HandleAsync(actorId, id, cancellationToken);
        if (OnlyPendingReceiptDelivery)
        {
            Requests = Requests.Where(HasPendingReceiptDelivery).ToArray();
        }

        if (CanChange)
        {
            MentionCandidates = await listMentionCandidates.HandleAsync(
                actorId,
                id,
                cancellationToken);
        }
    }
}

