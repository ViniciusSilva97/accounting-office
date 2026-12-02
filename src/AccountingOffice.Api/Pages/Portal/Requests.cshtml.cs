using System.ComponentModel.DataAnnotations;
using AccountingOffice.Application.Documents;
using AccountingOffice.Application.Offices;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.ServiceRequests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Portal;

[Authorize(Policy = "ClientPortal")]
public sealed class RequestsModel(
    ListPortalServiceRequestsHandler listRequests,
    OpenServiceRequestHandler openRequest,
    AddPortalRequestCommentHandler addComment,
    DecideServiceRequestApprovalHandler decideApproval,
    ListPortalDocumentsHandler listDocuments,
    LinkRequestDocumentHandler linkDocument,
    UploadPortalRequestDocumentHandler uploadDocument,
    OfficeTimeZoneResolver timeZoneResolver) : PageModel
{
    [BindProperty]
    public RequestInput Input { get; set; } = new();

    public IReadOnlyList<ServiceRequestSnapshot> Requests { get; private set; } = [];
    public IReadOnlyList<ClientDocumentSnapshot> Documents { get; private set; } = [];
    public Guid? AttachmentRequestId { get; private set; }
    public string? AttachmentTitle { get; private set; }
    public string? AttachmentError { get; private set; }

    public Guid? AttachedRequestId { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        AttachedRequestId = TempData[nameof(AttachedRequestId)] as Guid?;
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

    public async Task<IActionResult> OnPostCommentAsync(
        Guid requestId,
        string message,
        CancellationToken cancellationToken)
    {
        try
        {
            await addComment.HandleAsync(
                new AddPortalRequestCommentCommand(
                    CurrentUser.ClientId(User),
                    CurrentUser.ClientContactId(User),
                    requestId,
                    message),
                cancellationToken);
            TempData["Notice"] = "Comentário enviado ao escritório.";
            return RedirectToPage();
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostApprovalAsync(
        Guid requestId,
        bool approved,
        string? message,
        CancellationToken cancellationToken)
    {
        try
        {
            await decideApproval.HandleAsync(
                new DecideServiceRequestApprovalCommand(
                    CurrentUser.ClientId(User),
                    CurrentUser.ClientContactId(User),
                    requestId,
                    approved,
                    message),
                cancellationToken);
            TempData["Notice"] = approved
                ? "Aprovação confirmada."
                : "Solicitação devolvida ao escritório.";
            return RedirectToPage();
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostLinkDocumentAsync(
        Guid requestId,
        Guid documentId,
        CancellationToken cancellationToken)
    {
        try
        {
            await linkDocument.LinkPortalAsync(
                new LinkPortalRequestDocumentCommand(
                    CurrentUser.ClientId(User),
                    CurrentUser.ClientContactId(User),
                    requestId,
                    documentId),
                cancellationToken);
            TempData["Notice"] = "Documento vinculado à solicitação.";
            return RedirectToPage();
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostUnlinkDocumentAsync(
        Guid requestId,
        Guid documentId,
        CancellationToken cancellationToken)
    {
        try
        {
            await linkDocument.UnlinkPortalAsync(
                new UnlinkPortalRequestDocumentCommand(
                    CurrentUser.ClientId(User),
                    CurrentUser.ClientContactId(User),
                    requestId,
                    documentId),
                cancellationToken);
            TempData["Notice"] = "Documento desvinculado. O histórico foi preservado.";
            return RedirectToPage();
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostAttachAsync(
        Guid requestId, string? attachmentTitle, IFormFile? attachmentFile, CancellationToken cancellationToken)
    {
        var returnFragment = Request.Headers["HX-Request"] == "true"
            && Request.Headers["HX-Target"] == $"request-attachments-{requestId}";
        var title = attachmentTitle?.Trim();
        if (attachmentFile is null || attachmentFile.Length == 0)
        {
            AttachmentError = "Selecione o arquivo que deseja anexar.";
        }
        else if (string.IsNullOrEmpty(title) || title.Length > 180)
        {
            AttachmentError = "Informe um título de até 180 caracteres.";
        }
        else
        {
            try
            {
                await using var content = attachmentFile.OpenReadStream();
                await uploadDocument.HandleAsync(new UploadPortalRequestDocumentCommand(
                    CurrentUser.ClientId(User), CurrentUser.ClientContactId(User), requestId, title,
                    new ClientDocumentUpload(content, attachmentFile.FileName, attachmentFile.ContentType)),
                    cancellationToken);
                AttachedRequestId = requestId;
                if (!returnFragment)
                {
                    TempData[nameof(AttachedRequestId)] = requestId;
                    return RedirectToPage(null, null, null, $"request-files-{requestId}");
                }
            }
            catch (DomainException exception)
            {
                AttachmentError = exception.Message;
            }
        }

        if (AttachmentError is not null)
        {
            AttachmentRequestId = requestId;
            AttachmentTitle = title;
        }

        await LoadAsync(cancellationToken);
        if (!returnFragment)
        {
            return Page();
        }

        var request = Requests.SingleOrDefault(item => item.Id == requestId);
        if (request is null)
        {
            return NotFound();
        }

        var timezone = await timeZoneResolver.ResolveForClientAsync(CurrentUser.ClientId(User), cancellationToken);
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Request-Attachment"] = "rendered";
        return Partial("_RequestAttachments", new RequestAttachments(this, request, timezone));
    }

    public sealed record RequestAttachments(RequestsModel PageModel, ServiceRequestSnapshot Request, TimeZoneInfo TimeZone);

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
        ServiceRequestApprovalStatus.NotRequested => "Sem aprovação solicitada",
        ServiceRequestApprovalStatus.Pending => "Aguardando sua aprovação",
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
        ServiceRequestActivityType.Approved => "Aprovação confirmada",
        ServiceRequestActivityType.Rejected => "Aprovação rejeitada",
        ServiceRequestActivityType.DocumentLinked => "Documento vinculado",
        ServiceRequestActivityType.DocumentUnlinked => "Documento desvinculado",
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

    public bool CanUnlink(ServiceRequestDocumentLinkSnapshot link) =>
        link.LinkedByKind == ServiceRequestActorKind.ClientContact
        && link.LinkedByActorId == CurrentUser.ClientContactId(User);

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        Requests = await listRequests.HandleAsync(
            CurrentUser.ClientId(User),
            CurrentUser.ClientContactId(User),
            cancellationToken);
        Documents = await listDocuments.HandleAsync(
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
