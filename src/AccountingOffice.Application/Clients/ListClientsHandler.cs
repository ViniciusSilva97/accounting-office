using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;

namespace AccountingOffice.Application.Clients;

public sealed class ListClientsHandler(
    IClientRepository clients,
    ITeamMemberRepository members)
{
    public async Task<IReadOnlyList<ClientSnapshot>> HandleAsync(
        Guid actorId,
        CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(actorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        if (!actor.IsActive)
        {
            throw new DomainAuthorizationException("O usuário está inativo.");
        }

        var accessible = await clients.ListAccessibleAsync(
            actor.OfficeId,
            actor.Id,
            actor.Role == TeamRole.Admin,
            cancellationToken);
        return accessible.Select(ClientSnapshotFactory.Create).ToArray();
    }
}

