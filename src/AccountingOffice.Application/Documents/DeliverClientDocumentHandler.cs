using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.Documents;

public sealed class DeliverClientDocumentHandler(
    IClientRepository clients,
    ITeamMemberRepository members,
    IClientDocumentRepository documents,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task<ClientDocumentSnapshot> HandleAsync(
        DeliverClientDocumentCommand command,
        CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(command.ActorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(command.ClientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        client.EnsureCanChange(actor);
        var document = await documents.GetAsync(command.DocumentId, cancellationToken)
            ?? throw new DomainNotFoundException("Documento não encontrado.");
        if (document.ClientId != client.Id || document.OfficeId != client.OfficeId)
        {
            throw new DomainAuthorizationException(
                "O documento não pertence ao cliente informado.");
        }

        var previousActivityCount = document.Activities.Count;
        document.DeliverLatest(actor, clock.UtcNow);
        documents.AddActivity(document.Activities.Skip(previousActivityCount).Single());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ClientDocumentSnapshotFactory.Create(document);
    }
}

