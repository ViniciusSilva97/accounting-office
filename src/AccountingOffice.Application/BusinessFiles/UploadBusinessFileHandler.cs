using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.BusinessFiles;
using AccountingOffice.Domain.Clients;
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
    IApplicationClock clock,
    BusinessFileProcessingCoordinator coordinator)
{
    public async Task<BusinessFileSnapshot> HandleAsync(
        UploadBusinessFileCommand command,
        CancellationToken cancellationToken) =>
        (await HandleWithResultAsync(command, cancellationToken)).File;

    public async Task<BusinessFileUploadResult> HandleWithResultAsync(
        UploadBusinessFileCommand command,
        CancellationToken cancellationToken)
    {
        var client = await AuthorizeOfficeAsync(command, cancellationToken);
        return await StoreAsync(
            client,
            BusinessFileActorKind.OfficeMember,
            command.ActorId,
            command.Upload,
            processImmediately: true,
            cancellationToken);
    }

    public async Task<BusinessFileUploadResult> QueueWithResultAsync(
        UploadBusinessFileCommand command,
        CancellationToken cancellationToken)
    {
        var client = await AuthorizeOfficeAsync(command, cancellationToken);
        return await StoreAsync(
            client,
            BusinessFileActorKind.OfficeMember,
            command.ActorId,
            command.Upload,
            processImmediately: false,
            cancellationToken);
    }

    public async Task<BusinessFileSnapshot> HandlePortalAsync(
        UploadPortalBusinessFileCommand command,
        CancellationToken cancellationToken) =>
        (await HandlePortalWithResultAsync(command, cancellationToken)).File;

    public async Task<BusinessFileUploadResult> HandlePortalWithResultAsync(
        UploadPortalBusinessFileCommand command,
        CancellationToken cancellationToken)
    {
        var client = await AuthorizePortalAsync(command, cancellationToken);
        return await StoreAsync(
            client,
            BusinessFileActorKind.ClientContact,
            command.ContactId,
            command.Upload,
            processImmediately: true,
            cancellationToken);
    }

    public async Task<BusinessFileUploadResult> QueuePortalWithResultAsync(
        UploadPortalBusinessFileCommand command,
        CancellationToken cancellationToken)
    {
        var client = await AuthorizePortalAsync(command, cancellationToken);
        return await StoreAsync(
            client,
            BusinessFileActorKind.ClientContact,
            command.ContactId,
            command.Upload,
            processImmediately: false,
            cancellationToken);
    }

    private async Task<BusinessFileUploadResult> StoreAsync(
        Client client,
        BusinessFileActorKind actorKind,
        Guid actorId,
        BusinessFileUpload upload,
        bool processImmediately,
        CancellationToken cancellationToken)
    {
        var stored = await storage.SaveAsync(
            upload.Content,
            upload.FileName,
            upload.ContentType,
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
                return new BusinessFileUploadResult(
                    BusinessFileSnapshotFactory.Create(existing),
                    true);
            }

            var file = BusinessFile.Create(
                client.OfficeId,
                client.Id,
                actorKind,
                actorId,
                stored,
                clock.UtcNow);
            if (processImmediately)
            {
                return await coordinator.RunAsync(
                    async () =>
                    {
                        file.Queue(clock.UtcNow);
                        await files.AddAsync(file, cancellationToken);
                        await unitOfWork.SaveChangesAsync(cancellationToken);
                        return new BusinessFileUploadResult(
                            await processor.HandleCoordinatedAsync(
                                file.Id,
                                cancellationToken),
                            false);
                    },
                    cancellationToken);
            }

            file.Queue(clock.UtcNow);
            await files.AddAsync(file, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return new BusinessFileUploadResult(
                BusinessFileSnapshotFactory.Create(file),
                false);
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

    private async Task<Client> AuthorizeOfficeAsync(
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

        return client;
    }

    private async Task<Client> AuthorizePortalAsync(
        UploadPortalBusinessFileCommand command,
        CancellationToken cancellationToken)
    {
        var client = await clients.GetAsync(command.ClientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        EnsureActiveContact(client, command.ContactId);
        return client;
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

