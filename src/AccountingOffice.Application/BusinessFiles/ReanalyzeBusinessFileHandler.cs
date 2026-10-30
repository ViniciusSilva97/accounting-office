using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class ReanalyzeBusinessFileHandler(
    IClientRepository clients,
    ITeamMemberRepository members,
    IBusinessFileRepository files,
    ProcessBusinessFileHandler processor,
    IUnitOfWork unitOfWork,
    IApplicationClock clock,
    BusinessFileProcessingCoordinator coordinator)
{
    public async Task<BusinessFileSnapshot> HandleAsync(
        ReanalyzeBusinessFileCommand command,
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
                "Usuários de consulta não podem solicitar nova análise.");
        }

        return await coordinator.RunAsync(
            async () =>
            {
                var file = await files.GetAsync(command.FileId, cancellationToken)
                    ?? throw new DomainNotFoundException("Arquivo empresarial não encontrado.");
                if (file.ClientId != client.Id || file.OfficeId != client.OfficeId)
                {
                    throw new DomainAuthorizationException(
                        "O arquivo não pertence ao cliente informado.");
                }

                file.QueueForReanalysis(clock.UtcNow);
                await unitOfWork.SaveChangesAsync(cancellationToken);
                return await processor.HandleCoordinatedAsync(
                    file.Id,
                    cancellationToken);
            },
            cancellationToken);
    }
}

