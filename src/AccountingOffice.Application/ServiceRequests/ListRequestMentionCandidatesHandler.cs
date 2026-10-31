using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;

namespace AccountingOffice.Application.ServiceRequests;

public sealed class ListRequestMentionCandidatesHandler(
    IClientRepository clients,
    ITeamMemberRepository members)
{
    public async Task<IReadOnlyList<RequestMentionCandidateSnapshot>> HandleAsync(
        Guid actorId,
        Guid clientId,
        CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(actorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(clientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        client.EnsureCanChange(actor);

        var assignedMemberIds = client.Assignments
            .Where(assignment => assignment.RevokedAt is null)
            .Select(assignment => assignment.UserId)
            .ToHashSet();

        return (await members.ListByOfficeAsync(actor.OfficeId, cancellationToken))
            .Where(member => member.IsActive)
            .Where(member => member.Role == TeamRole.Admin || assignedMemberIds.Contains(member.Id))
            .Select(member => new RequestMentionCandidateSnapshot(
                member.Id,
                member.FullName,
                member.Id != actor.Id))
            .ToArray();
    }
}
