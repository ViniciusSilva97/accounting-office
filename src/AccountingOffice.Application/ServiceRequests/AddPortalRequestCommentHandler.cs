using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.ServiceRequests;
using AccountingOffice.Application.Notifications;
using AccountingOffice.Domain.Notifications;

namespace AccountingOffice.Application.ServiceRequests;

public sealed class AddPortalRequestCommentHandler(
    IClientRepository clients,
    IServiceRequestRepository requests,
    InternalNotificationPublisher notificationPublisher,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task<ServiceRequestSnapshot> HandleAsync(
        AddPortalRequestCommentCommand command,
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

        var request = await requests.GetAsync(command.RequestId, cancellationToken)
            ?? throw new DomainNotFoundException("Solicitação não encontrada.");
        if (request.ClientId != client.Id || request.OfficeId != client.OfficeId)
        {
            throw new DomainAuthorizationException(
                "A solicitação não pertence ao cliente autenticado.");
        }

        var now = clock.UtcNow;
        request.AddComment(
            ServiceRequestActorKind.ClientContact,
            command.ContactId,
            command.Message,
            now);
        var activity = request.Activities.Last();
        requests.AddActivity(activity);
        await notificationPublisher.PublishToClientAssigneesAsync(
            client,
            InternalNotificationType.ClientCommentAdded,
            activity.Id,
            now,
            cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceRequestSnapshotFactory.Create(request, includeInternalMetadata: false);
    }
}

