using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Clients;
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
        return await ListAsync(client.Id, cancellationToken);
    }

    public async Task<IReadOnlyList<BusinessFileSnapshot>> HandlePortalAsync(
        Guid clientId,
        Guid contactId,
        CancellationToken cancellationToken)
    {
        var client = await clients.GetAsync(clientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        EnsureActiveContact(client, contactId);
        return await ListAsync(client.Id, cancellationToken);
    }

    private async Task<IReadOnlyList<BusinessFileSnapshot>> ListAsync(
        Guid clientId,
        CancellationToken cancellationToken) =>
        (await files.ListByClientAsync(clientId, cancellationToken))
            .Select(BusinessFileSnapshotFactory.Create)
            .ToArray();

    private static void EnsureActiveContact(Client client, Guid contactId)
    {
        if (!client.Contacts.Any(contact => contact.Id == contactId && contact.IsActive))
        {
            throw new DomainAuthorizationException(
                "A identidade não está vinculada a um contato ativo deste cliente.");
        }
    }
}
