using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.Clients;

public sealed class ListClientAuditHandler(
    GetClientHandler getClient,
    IAuditRepository audit)
{
    public async Task<IReadOnlyList<AuditSnapshot>> HandleAsync(
        Guid actorId,
        Guid clientId,
        CancellationToken cancellationToken)
    {
        var client = await getClient.HandleAsync(actorId, clientId, cancellationToken);
        var events = await audit.ListByClientAsync(
            client.OfficeId,
            client.Id,
            cancellationToken);

        return events.Select(
                item => new AuditSnapshot(
                    item.Id,
                    item.ActorId,
                    item.ClientId,
                    item.Action,
                    item.ObjectType,
                    item.ObjectId,
                    item.MetadataJson,
                    item.OccurredAt))
            .ToArray();
    }
}

