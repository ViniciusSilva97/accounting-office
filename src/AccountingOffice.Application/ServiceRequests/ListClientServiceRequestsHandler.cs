using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.ServiceRequests;

public sealed class ListClientServiceRequestsHandler(
    IClientRepository clients,
    ITeamMemberRepository members,
    IServiceRequestRepository requests)
{
    public async Task<IReadOnlyList<ServiceRequestSnapshot>> HandleAsync(
        Guid actorId,
        Guid clientId,
        CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(actorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(clientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        client.EnsureCanView(actor);

        return (await requests.ListByClientAsync(client.Id, cancellationToken))
            .Select(request => ServiceRequestSnapshotFactory.Create(request))
            .ToArray();
    }
}

