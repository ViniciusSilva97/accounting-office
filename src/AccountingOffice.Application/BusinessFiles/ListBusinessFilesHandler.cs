using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class ListBusinessFilesHandler(
    IClientRepository clients,
    ITeamMemberRepository members,
    IBusinessFileRepository files)
{
    public async Task<IReadOnlyList<BusinessFileSnapshot>> HandleAsync(
        Guid actorId,
        Guid clientId,
        CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(actorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(clientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        client.EnsureCanView(actor);
        return (await files.ListByClientAsync(client.Id, cancellationToken))
            .Select(BusinessFileSnapshotFactory.Create)
            .ToArray();
    }
}
