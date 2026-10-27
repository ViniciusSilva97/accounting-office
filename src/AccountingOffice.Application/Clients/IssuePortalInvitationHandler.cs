using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.Clients;

public sealed class IssuePortalInvitationHandler(
    IClientRepository clients,
    ITeamMemberRepository members,
    IAuditRepository audit,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task<PortalInvitationResult> HandleAsync(
        IssuePortalInvitationCommand command,
        CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(command.ActorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(command.ClientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        var token = PortalToken.Create();
        var now = clock.UtcNow;
        var invitation = client.IssuePortalInvitation(
            command.ContactId,
            actor,
            PortalToken.Hash(token),
            now.AddHours(24),
            now);

        await clients.AddPortalInvitationAsync(invitation, cancellationToken);
        foreach (var domainEvent in client.PullDomainEvents())
        {
            await audit.AddAsync(AuditEventFactory.Create(domainEvent), cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new PortalInvitationResult(invitation.Id, token, invitation.ExpiresAt);
    }
}

