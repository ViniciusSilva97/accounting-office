using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.Clients;

public sealed class GetPortalInvitationHandler(
    IClientRepository clients,
    IApplicationClock clock)
{
    public async Task<PortalActivationPreview> HandleAsync(
        string token,
        CancellationToken cancellationToken)
    {
        var invitation = await FindUsableAsync(token, cancellationToken);
        var client = await clients.GetAsync(invitation.ClientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente do convite não encontrado.");
        var contact = client.Contacts.SingleOrDefault(
            item => item.Id == invitation.ContactId && item.IsActive)
            ?? throw new DomainNotFoundException("Contato ativo do convite não encontrado.");

        return new PortalActivationPreview(
            invitation.Id,
            contact.FullName,
            contact.Email,
            invitation.ExpiresAt);
    }

    internal async Task<ClientPortalInvitation> FindUsableAsync(
        string token,
        CancellationToken cancellationToken)
    {
        var hash = PortalToken.Hash(token);
        var invitation = string.IsNullOrEmpty(hash)
            ? null
            : await clients.GetPortalInvitationByTokenHashAsync(hash, cancellationToken);
        if (invitation is null)
        {
            throw new DomainNotFoundException("Convite inválido.");
        }

        invitation.EnsureUsable(clock.UtcNow);
        return invitation;
    }
}

