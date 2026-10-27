using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;

namespace AccountingOffice.Application.Notifications;

public sealed class ListInternalNotificationsHandler(
    IInternalNotificationRepository notifications,
    IClientRepository clients,
    ITeamMemberRepository members)
{
    public async Task<IReadOnlyList<InternalNotificationSnapshot>> HandleAsync(
        Guid actorId,
        int limit,
        CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(actorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        if (!actor.IsActive)
        {
            throw new DomainAuthorizationException("O usuário está inativo.");
        }

        var accessibleClients = await clients.ListAccessibleAsync(
            actor.OfficeId,
            actor.Id,
            actor.Role == TeamRole.Admin,
            cancellationToken);
        var names = accessibleClients.ToDictionary(
            client => client.Id,
            client => string.IsNullOrWhiteSpace(client.TradeName)
                ? client.LegalName
                : client.TradeName);
        var recent = await notifications.ListRecentAsync(
            actor.OfficeId,
            actor.Id,
            names.Keys.ToArray(),
            Math.Clamp(limit, 1, 100),
            cancellationToken);
        return recent
            .Where(notification => names.ContainsKey(notification.ClientId))
            .Select(notification => InternalNotificationSnapshotFactory.Create(
                notification,
                names[notification.ClientId]))
            .ToArray();
    }
}

