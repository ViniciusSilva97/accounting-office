using AccountingOffice.Application.Clients;
using AccountingOffice.Api.Realtime;
using AccountingOffice.Application.Documents;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Application.Support;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Support;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
public sealed class SupportModel(
    GetClientHandler getClient,
    ListClientSupportConversationsHandler listConversations,
    AddOfficeSupportMessageHandler addMessage,
    SetSupportConversationClosedHandler setClosed,
    ListClientServiceRequestsHandler listRequests,
    ListClientDocumentsHandler listDocuments,
    OfficeMessageReadService messageReads) : PageModel
{
    public ClientSnapshot Client { get; private set; } = null!;
    public IReadOnlyList<SupportConversationSnapshot> Conversations { get; private set; } = [];
    public IReadOnlyList<ServiceRequestSnapshot> Requests { get; private set; } = [];
    public IReadOnlyList<ClientDocumentSnapshot> Documents { get; private set; } = [];
    public bool CanChange => !User.IsInRole(TeamRole.Viewer.ToString());
    public IReadOnlySet<Guid> UnreadEntryIds { get; private set; } = new HashSet<Guid>();

    public async Task OnGetAsync(Guid id, CancellationToken cancellationToken) =>
        await LoadAsync(id, cancellationToken);

    public async Task<IActionResult> OnPostReadMessagesAsync(Guid id, Guid conversationId, Guid[]? entryIds,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return BadRequest();
        await messageReads.MarkReadAsync(User, id, conversationId, entryIds, cancellationToken);
        TempData["Notice"] = "Mensagens marcadas como lidas nesta conta.";
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostMessageAsync(
        Guid id,
        Guid conversationId,
        string message,
        CancellationToken cancellationToken)
    {
        try
        {
            await addMessage.HandleAsync(
                new AddOfficeSupportMessageCommand(
                    CurrentUser.TeamMemberId(User),
                    id,
                    conversationId,
                    message),
                cancellationToken);
            TempData["Notice"] = "Resposta enviada ao cliente.";
            return RedirectToPage(new { id });
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostStatusAsync(
        Guid id,
        Guid conversationId,
        bool closed,
        CancellationToken cancellationToken)
    {
        try
        {
            await setClosed.HandleAsync(
                new SetSupportConversationClosedCommand(
                    CurrentUser.TeamMemberId(User),
                    id,
                    conversationId,
                    closed),
                cancellationToken);
            TempData["Notice"] = closed ? "Atendimento encerrado." : "Atendimento reaberto.";
            return RedirectToPage(new { id });
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public string StatusLabel(SupportConversationStatus status) => status switch
    {
        SupportConversationStatus.WaitingOffice => "Aguardando escritório",
        SupportConversationStatus.WaitingClient => "Aguardando cliente",
        SupportConversationStatus.Closed => "Encerrado",
        _ => status.ToString(),
    };

    public string? RequestTitle(Guid? requestId) => requestId is Guid value
        ? Requests.SingleOrDefault(request => request.Id == value)?.Title
        : null;

    public string? DocumentTitle(Guid? documentId) => documentId is Guid value
        ? Documents.SingleOrDefault(document => document.Id == value)?.Title
        : null;

    private async Task LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        var actorId = CurrentUser.TeamMemberId(User);
        Client = await getClient.HandleAsync(actorId, id, cancellationToken);
        Conversations = await listConversations.HandleAsync(actorId, id, cancellationToken);
        Requests = await listRequests.HandleAsync(actorId, id, cancellationToken);
        Documents = await listDocuments.HandleAsync(actorId, id, cancellationToken);
        UnreadEntryIds = (await messageReads.GetUnreadAsync(User, id, cancellationToken)).ToHashSet();
    }
}
