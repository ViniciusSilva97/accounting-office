using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;

namespace AccountingOffice.Application.Clients;

public sealed class GetClientHandler(
    IClientRepository clients,
    ITeamMemberRepository members)
{
    public async Task<ClientSnapshot> HandleAsync(
        Guid actorId,
        Guid clientId,
        CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(actorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(clientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        var assigned = client.Assignments.Any(
            assignment => assignment.UserId == actor.Id && assignment.RevokedAt is null);

        if (!actor.IsActive || actor.OfficeId != client.OfficeId
            || (actor.Role != TeamRole.Admin && !assigned))
        {
            throw new DomainAuthorizationException("Você não pode consultar este cliente.");
        }

        return ClientSnapshotFactory.Create(client);
    }
}
