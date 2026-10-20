using AccountingOffice.Application.Abstractions;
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
        var file = await files.GetAsync(fileId, cancellationToken)
            ?? throw new DomainNotFoundException("Arquivo empresarial não encontrado.");
        if (file.ClientId != client.Id || file.OfficeId != client.OfficeId)
        {
            throw new DomainAuthorizationException(
                "O arquivo não pertence ao cliente informado.");
        }

        return new BusinessFileDownload(
            await storage.OpenReadAsync(file.StorageKey, cancellationToken),
            file.OriginalFileName,
            file.ContentType);
    }
}
