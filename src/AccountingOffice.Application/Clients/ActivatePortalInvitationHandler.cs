using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.Clients;

public sealed class ActivatePortalInvitationHandler(
    IClientRepository clients,
    IExternalIdentityProvisioner identities,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task<PortalActivationResult> HandleAsync(
        ActivatePortalInvitationCommand command,
        CancellationToken cancellationToken)
    {
        var hash = PortalToken.Hash(command.Token);
        var invitation = string.IsNullOrEmpty(hash)
            ? null
            : await clients.GetPortalInvitationByTokenHashAsync(hash, cancellationToken);
        if (invitation is null)
        {
            throw new DomainNotFoundException("Convite inválido.");
        }

        var now = clock.UtcNow;
        invitation.EnsureUsable(now);
        var client = await clients.GetAsync(invitation.ClientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente do convite não encontrado.");
        var contact = client.Contacts.SingleOrDefault(
            item => item.Id == invitation.ContactId && item.IsActive)
            ?? throw new DomainNotFoundException("Contato ativo do convite não encontrado.");

        var userId = await identities.CreatePendingMfaAsync(
            invitation.Id,
            invitation.OfficeId,
            invitation.ClientId,
            invitation.ContactId,
            contact.Email,
            contact.FullName,
            command.Password,
            cancellationToken);
        invitation.Consume(now);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new PortalActivationResult(userId);
    }
}

