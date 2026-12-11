using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.Documents;

public sealed class DownloadClientDocumentHandler(
    IClientRepository clients,
    IOfficeRepository offices,
    ITeamMemberRepository members,
    IClientDocumentRepository documents,
    IClientDocumentStorage storage)
{
    public async Task<ClientDocumentDownload> HandleOfficeAsync(
        Guid actorId,
        Guid clientId,
        Guid documentId,
        Guid versionId,
        CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(actorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(clientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        client.EnsureCanView(actor);
        var document = await GetOwnedDocumentAsync(
            documentId,
            client.Id,
            client.OfficeId,
            cancellationToken);
        var version = document.Versions.SingleOrDefault(item => item.Id == versionId)
            ?? throw new DomainNotFoundException("Versão do documento não encontrada.");
        return await OpenAsync(version, cancellationToken);
    }

    public async Task<ClientDocumentDownload> HandlePortalAsync(
        Guid clientId,
        Guid contactId,
        Guid documentId,
        Guid versionId,
        CancellationToken cancellationToken)
    {
        var client = await clients.GetAsync(clientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        if (!client.Contacts.Any(contact => contact.Id == contactId && contact.IsActive))
        {
            throw new DomainAuthorizationException(
                "A identidade não está vinculada a um contato ativo deste cliente.");
        }

        var office = await offices.GetAsync(client.OfficeId, cancellationToken)
            ?? throw new DomainNotFoundException("Escritório não encontrado.");
        if (!office.IsActive || !office.PortalDocumentsEnabled)
        {
            throw new DomainAuthorizationException("A área de documentos está desativada no portal deste escritório.");
        }

        var document = await GetOwnedDocumentAsync(
            documentId,
            client.Id,
            client.OfficeId,
            cancellationToken);
        var version = document.Versions.SingleOrDefault(item => item.Id == versionId)
            ?? throw new DomainNotFoundException("Versão do documento não encontrada.");
        if (!document.CanClientDownload(version))
        {
            throw new DomainAuthorizationException(
                "Esta versão ainda não foi entregue ao cliente.");
        }

        return await OpenAsync(version, cancellationToken);
    }

    private async Task<AccountingOffice.Domain.Documents.ClientDocument> GetOwnedDocumentAsync(
        Guid documentId,
        Guid clientId,
        Guid officeId,
        CancellationToken cancellationToken)
    {
        var document = await documents.GetAsync(documentId, cancellationToken)
            ?? throw new DomainNotFoundException("Documento não encontrado.");
        if (document.ClientId != clientId || document.OfficeId != officeId)
        {
            throw new DomainAuthorizationException(
                "O documento não pertence ao cliente autenticado.");
        }

        return document;
    }

    private async Task<ClientDocumentDownload> OpenAsync(
        AccountingOffice.Domain.Documents.ClientDocumentVersion version,
        CancellationToken cancellationToken) =>
        new(
            await storage.OpenReadAsync(version.StorageKey, cancellationToken),
            version.OriginalFileName,
            version.ContentType);
}
