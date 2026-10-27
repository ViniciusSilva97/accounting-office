using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class DownloadBusinessFileHandler(
    IClientRepository clients,
    ITeamMemberRepository members,
    IBusinessFileRepository files,
    IBusinessFileStorage storage)
{
    public async Task<BusinessFileDownload> HandleAsync(
        Guid actorId,
        Guid clientId,
        Guid fileId,
        CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(actorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(clientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        client.EnsureCanView(actor);
        return await OpenOwnedAsync(client, fileId, cancellationToken);
    }

    public async Task<BusinessFileDownload> HandlePortalAsync(
        Guid clientId,
        Guid contactId,
        Guid fileId,
        CancellationToken cancellationToken)
    {
        var client = await clients.GetAsync(clientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        EnsureActiveContact(client, contactId);
        return await OpenOwnedAsync(client, fileId, cancellationToken);
    }

    private async Task<BusinessFileDownload> OpenOwnedAsync(
        Client client,
        Guid fileId,
        CancellationToken cancellationToken)
    {
        var file = await files.GetAsync(fileId, cancellationToken)
            ?? throw new DomainNotFoundException("Arquivo empresarial não encontrado.");
        if (file.ClientId != client.Id || file.OfficeId != client.OfficeId)
        {
            throw new DomainAuthorizationException(
                "O arquivo não pertence ao cliente autenticado.");
        }

        return new BusinessFileDownload(
            await storage.OpenReadAsync(file.StorageKey, cancellationToken),
            file.OriginalFileName,
            file.ContentType);
    }

    private static void EnsureActiveContact(Client client, Guid contactId)
    {
        if (!client.Contacts.Any(contact => contact.Id == contactId && contact.IsActive))
        {
            throw new DomainAuthorizationException(
                "A identidade não está vinculada a um contato ativo deste cliente.");
        }
    }
}

