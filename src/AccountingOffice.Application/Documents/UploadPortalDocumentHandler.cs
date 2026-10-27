using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Application.Notifications;
using AccountingOffice.Domain.Notifications;

namespace AccountingOffice.Application.Documents;

public sealed class UploadPortalDocumentHandler(
    IClientRepository clients,
    IClientDocumentRepository documents,
    IClientDocumentStorage storage,
    InternalNotificationPublisher notificationPublisher,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task<ClientDocumentSnapshot> HandleAsync(
        UploadPortalDocumentCommand command,
        CancellationToken cancellationToken)
    {
        var client = await clients.GetAsync(command.ClientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        if (!client.Contacts.Any(
                contact => contact.Id == command.ContactId && contact.IsActive))
        {
            throw new DomainAuthorizationException(
                "A identidade não está vinculada a um contato ativo deste cliente.");
        }

        var stored = await storage.SaveAsync(
            command.Upload.Content,
            command.Upload.FileName,
            command.Upload.ContentType,
            cancellationToken);
        try
        {
            var now = clock.UtcNow;
            var document = ClientDocument.Create(
                client.OfficeId,
                client.Id,
                ClientDocumentActorKind.ClientContact,
                command.ContactId,
                command.Title,
                command.Category,
                command.Competence,
                stored,
                now);
            await documents.AddAsync(document, cancellationToken);
            await notificationPublisher.PublishToClientAssigneesAsync(
                client,
                InternalNotificationType.DocumentUploaded,
                document.Id,
                now,
                cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return ClientDocumentSnapshotFactory.Create(document, portalView: true);
        }
        catch
        {
            await storage.DeleteAsync(stored.StorageKey, CancellationToken.None);
            throw;
        }
    }
}

