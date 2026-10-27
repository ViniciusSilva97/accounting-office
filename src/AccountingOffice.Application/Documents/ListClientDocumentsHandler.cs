using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.Documents;

public sealed class ListClientDocumentsHandler(
    IClientRepository clients,
    ITeamMemberRepository members,
    IClientDocumentRepository documents)
{
    public async Task<IReadOnlyList<ClientDocumentSnapshot>> HandleAsync(
        Guid actorId,
        Guid clientId,
        CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(actorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(clientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        client.EnsureCanView(actor);

        return (await documents.ListByClientAsync(client.Id, cancellationToken))
            .Select(document => ClientDocumentSnapshotFactory.Create(document))
            .ToArray();
    }
}

