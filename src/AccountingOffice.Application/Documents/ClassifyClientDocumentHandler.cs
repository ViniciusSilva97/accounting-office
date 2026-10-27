using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.Documents;

public sealed class ClassifyClientDocumentHandler(
    IClientRepository clients,
    ITeamMemberRepository members,
    IClientDocumentRepository documents,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task<ClientDocumentSnapshot> HandleAsync(
        ClassifyClientDocumentCommand command,
        CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(command.ActorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(command.ClientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        client.EnsureCanChange(actor);
        var document = await documents.GetAsync(command.DocumentId, cancellationToken)
            ?? throw new DomainNotFoundException("Documento não encontrado.");
        EnsureOwnership(document.ClientId, document.OfficeId, client.Id, client.OfficeId);

        var previousActivityCount = document.Activities.Count;
        if (document.Classify(
                actor,
                command.Title,
                command.Category,
                command.Competence,
                clock.UtcNow))
        {
            documents.AddActivity(document.Activities.Skip(previousActivityCount).Single());
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return ClientDocumentSnapshotFactory.Create(document);
    }

    private static void EnsureOwnership(
        Guid documentClientId,
        Guid documentOfficeId,
        Guid clientId,
        Guid officeId)
    {
        if (documentClientId != clientId || documentOfficeId != officeId)
        {
            throw new DomainAuthorizationException(
                "O documento não pertence ao cliente informado.");
        }
    }
}

