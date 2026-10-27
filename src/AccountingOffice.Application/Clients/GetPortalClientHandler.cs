using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.Clients;

public sealed class GetPortalClientHandler(IClientRepository clients)
{
    public async Task<PortalClientSnapshot> HandleAsync(
        Guid clientId,
        Guid contactId,
        CancellationToken cancellationToken)
    {
        var client = await clients.GetAsync(clientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        var contact = client.Contacts.SingleOrDefault(
            item => item.Id == contactId && item.IsActive)
            ?? throw new DomainAuthorizationException(
                "A identidade não está vinculada a um contato ativo deste cliente.");

        return new PortalClientSnapshot(
            client.Id,
            client.LegalName,
            client.TradeName,
            client.Status,
            contact.Id,
            contact.FullName,
            contact.Email);
    }
}

