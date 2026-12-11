using System.ComponentModel.DataAnnotations;
using AccountingOffice.Api.Realtime;
using AccountingOffice.Api.Security;
using AccountingOffice.Application.Documents;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Application.Support;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Support;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Portal;

[Authorize(Policy = "ClientPortal")]
public sealed class SupportModel(
    ListPortalSupportConversationsHandler listConversations,
    OpenSupportConversationHandler openConversation,
    AddPortalSupportMessageHandler addMessage,
    ListPortalServiceRequestsHandler listRequests,
    ListPortalDocumentsHandler listDocuments,
    PortalMessageReadService messageReads,
    PortalFileAccess filesAccess,
    PortalConversationAccess conversationAccess,
    PortalRequestAccess requestAccess) : PageModel
{
    [BindProperty]
    public SupportInput Input { get; set; } = new();

    public IReadOnlyList<SupportConversationSnapshot> Conversations { get; private set; } = [];
    public SupportConversationSnapshot? SelectedConversation { get; private set; }
    public IReadOnlyList<ServiceRequestSnapshot> Requests { get; private set; } = [];
    public IReadOnlyList<ClientDocumentSnapshot> Documents { get; private set; } = [];

    public IReadOnlySet<Guid> UnreadEntryIds { get; private set; } = new HashSet<Guid>();

    public async Task<IActionResult> OnGetAsync(Guid? conversationId, CancellationToken cancellationToken)
    {
        if (!await conversationAccess.IsEnabledAsync(User, cancellationToken))
        {
            return RedirectToPage("/Portal/Index");
        }

        await LoadAsync(cancellationToken, conversationId);
        return conversationId is not null && SelectedConversation is null ? NotFound() : Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        await conversationAccess.RequireAsync(User, cancellationToken);
        if (Input.RelatedDocumentId is not null)
        {
            await filesAccess.RequireReadingAsync(User, cancellationToken);
        }

        if (Input.RelatedServiceRequestId is not null)
        {
            await requestAccess.RequireAsync(User, cancellationToken);
        }

        if (!ModelState.IsValid)
        {
            await LoadAsync(cancellationToken);
            return Page();
        }

        try
        {
            var conversation = await openConversation.HandleAsync(
                new OpenSupportConversationCommand(
                    CurrentUser.ClientId(User),
                    CurrentUser.ClientContactId(User),
                    Input.Subject,
                    Input.Message,
                    Input.RelatedServiceRequestId,
                    Input.RelatedDocumentId),
                cancellationToken);
            TempData["Notice"] = "Atendimento enviado ao escritório com segurança.";
            return RedirectToPage(new { conversationId = conversation.Id });
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostMessageAsync(
        Guid conversationId,
        string message,
        CancellationToken cancellationToken)
    {
        await conversationAccess.RequireAsync(User, cancellationToken);
        try
        {
            await addMessage.HandleAsync(
                new AddPortalSupportMessageCommand(
                    CurrentUser.ClientId(User),
                    CurrentUser.ClientContactId(User),
                    conversationId,
                    message),
                cancellationToken);
            TempData["Notice"] = "Mensagem enviada ao escritório.";
            return RedirectToPage(new { conversationId });
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(cancellationToken, conversationId);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostReadMessagesAsync(Guid conversationId, Guid[]? entryIds,
        CancellationToken cancellationToken)
    {
        await conversationAccess.RequireAsync(User, cancellationToken);
        await messageReads.MarkReadAsync(User, conversationId, entryIds, cancellationToken);
        TempData["Notice"] = "Mensagens marcadas como lidas nesta conta.";
        return RedirectToPage(new { conversationId });
    }

    public string StatusLabel(SupportConversationStatus status) => status switch
    {
        SupportConversationStatus.WaitingOffice => "Aguardando escritório",
        SupportConversationStatus.WaitingClient => "Aguardando você",
        SupportConversationStatus.Closed => "Encerrado",
        _ => status.ToString(),
    };

    public string? RequestTitle(Guid? requestId) => requestId is Guid id
        ? Requests.SingleOrDefault(request => request.Id == id)?.Title
        : null;

    public string? DocumentTitle(Guid? documentId) => documentId is Guid id
        ? Documents.SingleOrDefault(document => document.Id == id)?.Title
        : null;

    private async Task LoadAsync(CancellationToken cancellationToken, Guid? conversationId = null)
    {
        var clientId = CurrentUser.ClientId(User);
        var contactId = CurrentUser.ClientContactId(User);
        Conversations = await listConversations.HandleAsync(clientId, contactId, cancellationToken);
        SelectedConversation = conversationId is { } selected
            ? Conversations.SingleOrDefault(conversation => conversation.Id == selected)
            : Conversations.FirstOrDefault();
        Requests = await listRequests.HandleAsync(clientId, contactId, cancellationToken);
        Documents = await listDocuments.HandleAsync(clientId, contactId, cancellationToken);
        UnreadEntryIds = (await messageReads.GetUnreadAsync(User, cancellationToken)).ToHashSet();
    }

    public sealed class SupportInput
    {
        [Required(ErrorMessage = "Informe o assunto.")]
        [StringLength(180)]
        public string Subject { get; set; } = string.Empty;

        [Required(ErrorMessage = "Descreva como o escritório pode ajudar.")]
        [StringLength(4000)]
        public string Message { get; set; } = string.Empty;

        public Guid? RelatedServiceRequestId { get; set; }
        public Guid? RelatedDocumentId { get; set; }
    }
}

