using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Notifications;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Notifications;
using AccountingOffice.Domain.Support;

namespace AccountingOffice.Application.Support;

public sealed class OpenSupportConversationHandler(
    IClientRepository clients,
    IServiceRequestRepository requests,
    IClientDocumentRepository documents,
    ISupportConversationRepository conversations,
    InternalNotificationPublisher notificationPublisher,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task<SupportConversationSnapshot> HandleAsync(
        OpenSupportConversationCommand command,
        CancellationToken cancellationToken)
    {
        var client = await SupportConversationAuthorization.GetPortalClientAsync(
            clients,
            command.ClientId,
            command.ContactId,
            cancellationToken);
        await SupportConversationAuthorization.EnsureRelatedRecordsAsync(
            client.Id,
            command.RelatedServiceRequestId,
            command.RelatedDocumentId,
            requests,
            documents,
            cancellationToken);

        var now = clock.UtcNow;
        var conversation = SupportConversation.Open(
            client.OfficeId,
            client.Id,
            command.ContactId,
            command.Subject,
            command.Message,
            command.RelatedServiceRequestId,
            command.RelatedDocumentId,
            now);
        await conversations.AddAsync(conversation, cancellationToken);
        await notificationPublisher.PublishToClientAssigneesAsync(
            client,
            InternalNotificationType.SupportConversationOpened,
            conversation.Id,
            now,
            cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return SupportConversationSnapshotFactory.Create(conversation);
    }
}

public sealed class ListPortalSupportConversationsHandler(
    IClientRepository clients,
    ISupportConversationRepository conversations)
{
    public async Task<IReadOnlyList<SupportConversationSnapshot>> HandleAsync(
        Guid clientId,
        Guid contactId,
        CancellationToken cancellationToken)
    {
        var client = await SupportConversationAuthorization.GetPortalClientAsync(
            clients,
            clientId,
            contactId,
            cancellationToken);
        return (await conversations.ListByClientAsync(client.Id, cancellationToken))
            .Select(SupportConversationSnapshotFactory.Create)
            .ToArray();
    }
}

public sealed class ListClientSupportConversationsHandler(
    IClientRepository clients,
    ITeamMemberRepository members,
    ISupportConversationRepository conversations)
{
    public async Task<IReadOnlyList<SupportConversationSnapshot>> HandleAsync(
        Guid actorId,
        Guid clientId,
        CancellationToken cancellationToken)
    {
        var (_, client) = await SupportConversationAuthorization.GetOfficeClientAsync(
            clients,
            members,
            actorId,
            clientId,
            false,
            cancellationToken);
        return (await conversations.ListByClientAsync(client.Id, cancellationToken))
            .Select(SupportConversationSnapshotFactory.Create)
            .ToArray();
    }
}

public sealed class AddPortalSupportMessageHandler(
    IClientRepository clients,
    ISupportConversationRepository conversations,
    InternalNotificationPublisher notificationPublisher,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task<SupportConversationSnapshot> HandleAsync(
        AddPortalSupportMessageCommand command,
        CancellationToken cancellationToken)
    {
        var client = await SupportConversationAuthorization.GetPortalClientAsync(
            clients,
            command.ClientId,
            command.ContactId,
            cancellationToken);
        var conversation = await SupportConversationAuthorization.GetConversationAsync(
            conversations,
            command.ConversationId,
            client.Id,
            client.OfficeId,
            cancellationToken);

        var now = clock.UtcNow;
        conversation.AddClientMessage(command.ContactId, command.Message, now);
        var entry = conversation.Entries.Last();
        conversations.AddEntry(entry);
        await notificationPublisher.PublishToClientAssigneesAsync(
            client,
            InternalNotificationType.SupportMessageAdded,
            conversation.Id,
            now,
            cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return SupportConversationSnapshotFactory.Create(conversation);
    }
}

public sealed class AddOfficeSupportMessageHandler(
    IClientRepository clients,
    ITeamMemberRepository members,
    ISupportConversationRepository conversations,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task<SupportConversationSnapshot> HandleAsync(
        AddOfficeSupportMessageCommand command,
        CancellationToken cancellationToken)
    {
        var (actor, client) = await SupportConversationAuthorization.GetOfficeClientAsync(
            clients,
            members,
            command.ActorId,
            command.ClientId,
            true,
            cancellationToken);
        var conversation = await SupportConversationAuthorization.GetConversationAsync(
            conversations,
            command.ConversationId,
            client.Id,
            client.OfficeId,
            cancellationToken);

        conversation.AddOfficeMessage(actor, command.Message, clock.UtcNow);
        conversations.AddEntry(conversation.Entries.Last());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return SupportConversationSnapshotFactory.Create(conversation);
    }
}

public sealed class SetSupportConversationClosedHandler(
    IClientRepository clients,
    ITeamMemberRepository members,
    ISupportConversationRepository conversations,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task<SupportConversationSnapshot> HandleAsync(
        SetSupportConversationClosedCommand command,
        CancellationToken cancellationToken)
    {
        var (actor, client) = await SupportConversationAuthorization.GetOfficeClientAsync(
            clients,
            members,
            command.ActorId,
            command.ClientId,
            true,
            cancellationToken);
        var conversation = await SupportConversationAuthorization.GetConversationAsync(
            conversations,
            command.ConversationId,
            client.Id,
            client.OfficeId,
            cancellationToken);

        var entryCount = conversation.Entries.Count;
        if (command.Closed)
        {
            conversation.Close(actor, clock.UtcNow);
        }
        else
        {
            conversation.Reopen(actor, clock.UtcNow);
        }

        if (conversation.Entries.Count != entryCount)
        {
            conversations.AddEntry(conversation.Entries.Last());
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return SupportConversationSnapshotFactory.Create(conversation);
    }
}

internal static class SupportConversationAuthorization
{
    public static async Task<Client> GetPortalClientAsync(
        IClientRepository clients,
        Guid clientId,
        Guid contactId,
        CancellationToken cancellationToken)
    {
        var client = await clients.GetAsync(clientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        if (!client.Contacts.Any(contact => contact.Id == contactId && contact.IsActive))
        {
            throw new DomainAuthorizationException(
                "A identidade não está vinculada a um contato ativo deste cliente.");
        }

        return client;
    }

    public static async Task<(TeamMember Actor, Client Client)>
        GetOfficeClientAsync(
            IClientRepository clients,
            ITeamMemberRepository members,
            Guid actorId,
            Guid clientId,
            bool change,
            CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(actorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(clientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        if (change)
        {
            client.EnsureCanChange(actor);
        }
        else
        {
            client.EnsureCanView(actor);
        }

        return (actor, client);
    }

    public static async Task<SupportConversation> GetConversationAsync(
        ISupportConversationRepository conversations,
        Guid conversationId,
        Guid clientId,
        Guid officeId,
        CancellationToken cancellationToken)
    {
        var conversation = await conversations.GetAsync(conversationId, cancellationToken)
            ?? throw new DomainNotFoundException("Atendimento não encontrado.");
        if (conversation.ClientId != clientId || conversation.OfficeId != officeId)
        {
            throw new DomainAuthorizationException(
                "O atendimento não pertence ao cliente informado.");
        }

        return conversation;
    }

    public static async Task EnsureRelatedRecordsAsync(
        Guid clientId,
        Guid? requestId,
        Guid? documentId,
        IServiceRequestRepository requests,
        IClientDocumentRepository documents,
        CancellationToken cancellationToken)
    {
        if (requestId is Guid relatedRequestId)
        {
            var request = await requests.GetAsync(relatedRequestId, cancellationToken)
                ?? throw new DomainNotFoundException("Solicitação relacionada não encontrada.");
            if (request.ClientId != clientId)
            {
                throw new DomainAuthorizationException(
                    "A solicitação relacionada não pertence ao cliente autenticado.");
            }
        }

        if (documentId is Guid relatedDocumentId)
        {
            var document = await documents.GetAsync(relatedDocumentId, cancellationToken)
                ?? throw new DomainNotFoundException("Documento relacionado não encontrado.");
            if (document.ClientId != clientId)
            {
                throw new DomainAuthorizationException(
                    "O documento relacionado não pertence ao cliente autenticado.");
            }
        }
    }
}
