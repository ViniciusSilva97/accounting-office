using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.ServiceRequests;

public sealed class ListPortalServiceRequestsHandler(
    IClientRepository clients,
    IServiceRequestRepository requests)
{
    public async Task<IReadOnlyList<ServiceRequestSnapshot>> HandleAsync(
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

        return (await requests.ListByClientAsync(client.Id, cancellationToken))
            .Select(request => ServiceRequestSnapshotFactory.Create(
                request,
                includeInternalMetadata: false))
            .ToArray();
    }
}

