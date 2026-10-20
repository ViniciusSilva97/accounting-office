using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.BusinessFiles;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class UploadBusinessFileHandler(
    IClientRepository clients,
    ITeamMemberRepository members,
    IBusinessFileRepository files,
    IBusinessFileStorage storage,
    ProcessBusinessFileHandler processor,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task<BusinessFileSnapshot> HandleAsync(
        UploadBusinessFileCommand command,
        CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(command.ActorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(command.ClientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        client.EnsureCanChange(actor);
        if (actor.Role == TeamRole.Viewer)
        {
            throw new DomainAuthorizationException(
                "Usuários de consulta não podem enviar arquivos para análise.");
        }

        var stored = await storage.SaveAsync(
            command.Upload.Content,
            command.Upload.FileName,
            command.Upload.ContentType,
            cancellationToken);
        try
        {
            var existing = await files.GetByHashAsync(
                client.OfficeId,
                client.Id,
                stored.Sha256,
                cancellationToken);
            if (existing is not null)
            {
                await storage.DeleteAsync(stored.StorageKey, CancellationToken.None);
                return BusinessFileSnapshotFactory.Create(existing);
            }

            var file = BusinessFile.Create(
                client.OfficeId,
                client.Id,
                BusinessFileActorKind.OfficeMember,
                actor.Id,
                stored,
                clock.UtcNow);
            file.Queue(clock.UtcNow);
            await files.AddAsync(file, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return await processor.HandleAsync(file.Id, cancellationToken);
        }
        catch
        {
            var existing = await files.GetByHashAsync(
                client.OfficeId,
                client.Id,
                stored.Sha256,
                CancellationToken.None);
            if (existing is null)
            {
                await storage.DeleteAsync(stored.StorageKey, CancellationToken.None);
            }

            throw;
        }
    }
}
