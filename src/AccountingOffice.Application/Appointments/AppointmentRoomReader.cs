using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Documents;
using AccountingOffice.Application.Support;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.Appointments;

public sealed record AppointmentRoomSnapshot(AppointmentRoomContext Context, SupportConversationSnapshot Conversation,
    IReadOnlyList<ClientDocumentSnapshot> Documents);

public sealed class AppointmentRoomReader(IAppointmentRoomAccess access, ISupportConversationRepository conversations,
    ListPortalDocumentsHandler portalDocuments, ListClientDocumentsHandler officeDocuments,
    DownloadClientDocumentHandler download)
{
    public async Task<AppointmentRoomSnapshot> ReadPortalAsync(Guid clientId, Guid contactId, Guid appointmentId, CancellationToken ct)
    {
        var context = await access.RequirePortalAsync(clientId, contactId, appointmentId, ct);
        var documents = await portalDocuments.HandleAsync(context.ClientId, contactId, ct);
        return new(context, await ConversationAsync(context, ct), documents.Where(item => item.Versions.Count > 0).ToArray());
    }

    public async Task<AppointmentRoomSnapshot> ReadOfficeAsync(Guid actorId, Guid appointmentId, CancellationToken ct)
    {
        var context = await access.RequireOfficeAsync(actorId, appointmentId, ct);
        return new(context, await ConversationAsync(context, ct),
            await officeDocuments.HandleAsync(actorId, context.ClientId, ct));
    }

    public async Task<ClientDocumentDownload> DownloadPortalAsync(Guid clientId, Guid contactId, Guid appointmentId,
        Guid documentId, Guid versionId, CancellationToken ct)
    {
        var context = await access.RequirePortalAsync(clientId, contactId, appointmentId, ct);
        return await download.HandlePortalAsync(context.ClientId, contactId, documentId, versionId, ct);
    }

    public async Task<ClientDocumentDownload> DownloadOfficeAsync(Guid actorId, Guid appointmentId,
        Guid documentId, Guid versionId, CancellationToken ct)
    {
        var context = await access.RequireOfficeAsync(actorId, appointmentId, ct);
        return await download.HandleOfficeAsync(actorId, context.ClientId, documentId, versionId, ct);
    }

    private async Task<SupportConversationSnapshot> ConversationAsync(AppointmentRoomContext context, CancellationToken ct)
    {
        var conversation = await conversations.GetAsync(context.ConversationId, ct)
            ?? throw new DomainNotFoundException("Conversa não encontrada.");
        if (conversation.ClientId != context.ClientId)
            throw new DomainAuthorizationException("A conversa não pertence a esta sala.");
        return SupportConversationSnapshotFactory.Create(conversation);
    }
}
