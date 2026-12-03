using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Notifications;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Notifications;
using AccountingOffice.Domain.ServiceRequests;

namespace AccountingOffice.Application.ServiceRequests;

public sealed class UploadPortalRequestDocumentHandler(
    IClientRepository clients,
    IServiceRequestRepository requests,
    IClientDocumentRepository documents,
    IClientDocumentStorage storage,
    InternalNotificationPublisher notificationPublisher,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task HandleAsync(UploadPortalRequestDocumentCommand command, CancellationToken cancellationToken)
    {
        var client = await clients.GetAsync(command.ClientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        if (!client.Contacts.Any(contact => contact.Id == command.ContactId && contact.IsActive))
        {
            throw new DomainAuthorizationException("A identidade não está vinculada a um contato ativo deste cliente.");
        }

        var request = await requests.GetAsync(command.RequestId, cancellationToken);
        if (request is null || request.ClientId != client.Id || request.OfficeId != client.OfficeId)
        {
            throw new DomainNotFoundException("Solicitação não encontrada.");
        }

        if (request.Status is ServiceRequestStatus.Resolved or ServiceRequestStatus.Cancelled)
        {
            throw new DomainConflictException("Solicitação encerrada. Não é possível anexar um comprovante.");
        }

        var category = request.Type switch
        {
            ServiceRequestType.Payroll => ClientDocumentCategory.Payroll,
            ServiceRequestType.Fiscal => ClientDocumentCategory.Fiscal,
            ServiceRequestType.Accounting => ClientDocumentCategory.Accounting,
            _ => ClientDocumentCategory.Other,
        };

        var stored = await storage.SaveAsync(command.Upload.Content, command.Upload.FileName,
            command.Upload.ContentType, cancellationToken);
        try
        {
            var now = clock.UtcNow;
            var document = ClientDocument.Create(client.OfficeId, client.Id, ClientDocumentActorKind.ClientContact,
                command.ContactId, command.Title, category, null, stored, now);
            var link = request.LinkDocument(ServiceRequestActorKind.ClientContact, command.ContactId,
                document.Id, ServiceRequestDocumentRole.Supporting, now);
            await documents.AddAsync(document, cancellationToken);
            requests.AddDocumentLink(link);
            requests.AddActivity(request.Activities.Last());
            await notificationPublisher.PublishToClientAssigneesAsync(client, InternalNotificationType.RequestDocumentLinked,
                request.Id, now, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await storage.DeleteAsync(stored.StorageKey, CancellationToken.None);
            throw;
        }
    }
}
