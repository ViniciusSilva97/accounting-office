using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Notifications;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Notifications;
using AccountingOffice.Domain.ServiceRequests;

namespace AccountingOffice.Application.ServiceRequests;

public sealed class LinkRequestDocumentHandler(
    IClientRepository clients,
    ITeamMemberRepository members,
    IServiceRequestRepository requests,
    IClientDocumentRepository documents,
    InternalNotificationPublisher notificationPublisher,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task<ServiceRequestSnapshot> LinkPortalAsync(
        LinkPortalRequestDocumentCommand command,
        CancellationToken cancellationToken)
    {
        var client = await GetPortalClientAsync(
            command.ClientId,
            command.ContactId,
            cancellationToken);
        var (request, document) = await GetOwnedItemsAsync(
            client.Id,
            client.OfficeId,
            command.RequestId,
            command.DocumentId,
            cancellationToken);
        var now = clock.UtcNow;
        var link = request.LinkDocument(
            ServiceRequestActorKind.ClientContact,
            command.ContactId,
            document.Id,
            ServiceRequestDocumentRole.Supporting,
            now);
        requests.AddDocumentLink(link);
        requests.AddActivity(request.Activities.Last());
        await notificationPublisher.PublishToClientAssigneesAsync(
            client,
            InternalNotificationType.RequestDocumentLinked,
            request.Id,
            now,
            cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceRequestSnapshotFactory.Create(request, includeInternalMetadata: false);
    }

    public async Task<ServiceRequestSnapshot> UnlinkPortalAsync(
        UnlinkPortalRequestDocumentCommand command,
        CancellationToken cancellationToken)
    {
        var client = await GetPortalClientAsync(
            command.ClientId,
            command.ContactId,
            cancellationToken);
        var (request, _) = await GetOwnedItemsAsync(
            client.Id,
            client.OfficeId,
            command.RequestId,
            command.DocumentId,
            cancellationToken);
        var activeLink = request.DocumentLinks.SingleOrDefault(
            link => link.DocumentId == command.DocumentId && link.IsActive);
        if (activeLink is null
            || activeLink.LinkedByKind != ServiceRequestActorKind.ClientContact
            || activeLink.LinkedByActorId != command.ContactId)
        {
            throw new DomainAuthorizationException(
                "O contato só pode desvincular documentos que ele próprio relacionou.");
        }

        request.UnlinkDocument(
            ServiceRequestActorKind.ClientContact,
            command.ContactId,
            command.DocumentId,
            clock.UtcNow);
        requests.AddActivity(request.Activities.Last());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceRequestSnapshotFactory.Create(request, includeInternalMetadata: false);
    }

    public async Task<ServiceRequestSnapshot> LinkOfficeAsync(
        LinkOfficeRequestDocumentCommand command,
        CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(command.ActorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(command.ClientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        client.EnsureCanChange(actor);
        var (request, document) = await GetOwnedItemsAsync(
            client.Id,
            client.OfficeId,
            command.RequestId,
            command.DocumentId,
            cancellationToken);
        var link = request.LinkDocument(
            ServiceRequestActorKind.OfficeMember,
            actor.Id,
            document.Id,
            command.Role,
            clock.UtcNow);
        requests.AddDocumentLink(link);
        requests.AddActivity(request.Activities.Last());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceRequestSnapshotFactory.Create(request);
    }

    public async Task<ServiceRequestSnapshot> UnlinkOfficeAsync(
        UnlinkOfficeRequestDocumentCommand command,
        CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(command.ActorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(command.ClientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        client.EnsureCanChange(actor);
        var (request, _) = await GetOwnedItemsAsync(
            client.Id,
            client.OfficeId,
            command.RequestId,
            command.DocumentId,
            cancellationToken);
        request.UnlinkDocument(
            ServiceRequestActorKind.OfficeMember,
            actor.Id,
            command.DocumentId,
            clock.UtcNow);
        requests.AddActivity(request.Activities.Last());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceRequestSnapshotFactory.Create(request);
    }

    private async Task<Client> GetPortalClientAsync(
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

    private async Task<(ServiceRequest Request, ClientDocument Document)>
        GetOwnedItemsAsync(
            Guid clientId,
            Guid officeId,
            Guid requestId,
            Guid documentId,
            CancellationToken cancellationToken)
    {
        var request = await requests.GetAsync(requestId, cancellationToken)
            ?? throw new DomainNotFoundException("Solicitação não encontrada.");
        var document = await documents.GetAsync(documentId, cancellationToken)
            ?? throw new DomainNotFoundException("Documento não encontrado.");
        if (request.ClientId != clientId
            || request.OfficeId != officeId
            || document.ClientId != clientId
            || document.OfficeId != officeId)
        {
            throw new DomainAuthorizationException(
                "A solicitação e o documento devem pertencer ao mesmo cliente.");
        }

        return (request, document);
    }
}

