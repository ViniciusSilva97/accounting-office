using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.Documents;

public sealed class ListPortalDocumentsHandler(
    IClientRepository clients,
    IClientDocumentRepository documents)
{
    public async Task<IReadOnlyList<ClientDocumentSnapshot>> HandleAsync(
        Guid clientId,
        Guid contactId,
        CancellationToken cancellationToken)
    {
        var client = await clients.GetAsync(clientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        if (!client.Contacts.Any(contact => contact.Id == contactId && contact.IsActive))
        {
            throw new DomainAuthorizationException(
                "A identidade não está vinculada a um contato ativo deste cliente.");
        }

        return (await documents.ListByClientAsync(client.Id, cancellationToken))
            .Select(document => ClientDocumentSnapshotFactory.Create(document, portalView: true))
            .ToArray();
    }
}

