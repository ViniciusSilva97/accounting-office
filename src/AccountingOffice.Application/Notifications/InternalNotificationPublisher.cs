using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Notifications;

namespace AccountingOffice.Application.Notifications;

public sealed class InternalNotificationPublisher(IInternalNotificationRepository notifications)
{
    public Task PublishToMemberAsync(
        Guid officeId,
        Guid recipientId,
        Guid clientId,
        InternalNotificationType type,
        Guid referenceId,
        DateTimeOffset createdAt,
        CancellationToken cancellationToken) =>
        notifications.AddRangeAsync(
            [
                InternalNotification.Create(
                    officeId,
                    recipientId,
                    clientId,
                    type,
                    referenceId,
                    createdAt),
            ],
            cancellationToken);

    public Task PublishToClientAssigneesAsync(
        Client client,
        InternalNotificationType type,
        Guid referenceId,
        DateTimeOffset createdAt,
        CancellationToken cancellationToken)
    {
        var items = client.Assignments
            .Where(assignment => assignment.RevokedAt is null)
            .Select(assignment => assignment.UserId)
            .Distinct()
            .Select(recipientId => InternalNotification.Create(
                client.OfficeId,
                recipientId,
                client.Id,
                type,
                referenceId,
                createdAt))
            .ToArray();
        return notifications.AddRangeAsync(items, cancellationToken);
    }
}

