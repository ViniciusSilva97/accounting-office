using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.ServiceRequests;
using AccountingOffice.Application.Notifications;
using AccountingOffice.Domain.Notifications;

namespace AccountingOffice.Application.ServiceRequests;

public sealed class OpenServiceRequestHandler(
    IClientRepository clients,
    IServiceRequestRepository requests,
    InternalNotificationPublisher notificationPublisher,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task<ServiceRequestSnapshot> HandleAsync(
        OpenServiceRequestCommand command,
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

        var now = clock.UtcNow;
        var request = ServiceRequest.Open(
            client.OfficeId,
            client.Id,
            command.ContactId,
            new OpenServiceRequestData(
                command.Type,
                command.Priority,
                command.Title,
                command.Description,
                command.Kind,
                command.Admission),
            now);
        await requests.AddAsync(request, cancellationToken);
        await notificationPublisher.PublishToClientAssigneesAsync(
            client,
            InternalNotificationType.ServiceRequestOpened,
            request.Id,
            now,
            cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceRequestSnapshotFactory.Create(request, includeInternalMetadata: false);
    }
}

