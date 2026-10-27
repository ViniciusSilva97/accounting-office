using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;

namespace AccountingOffice.Application.Documents;

public sealed record UploadOfficeDocumentCommand(
    Guid ActorId,
    Guid ClientId,
    string Title,
    ClientDocumentCategory Category,
    DateOnly? Competence,
    ClientDocumentUpload Upload);

public sealed class UploadOfficeDocumentHandler(
    IClientRepository clients,
    ITeamMemberRepository members,
    IClientDocumentRepository documents,
    IClientDocumentStorage storage,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task<ClientDocumentSnapshot> HandleAsync(
        UploadOfficeDocumentCommand command,
        CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(command.ActorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(command.ClientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        client.EnsureCanChange(actor);

        var stored = await storage.SaveAsync(
            command.Upload.Content,
            command.Upload.FileName,
            command.Upload.ContentType,
            cancellationToken);
        try
        {
            var now = clock.UtcNow;
            var document = ClientDocument.Create(
                client.OfficeId,
                client.Id,
                ClientDocumentActorKind.OfficeMember,
                actor.Id,
                command.Title,
                command.Category,
                command.Competence,
                stored,
                now);
            document.Classify(
                actor,
                command.Title,
                command.Category,
                command.Competence,
                now);
            document.CompleteReview(actor, now);
            document.DeliverLatest(actor, now);
            await documents.AddAsync(document, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return ClientDocumentSnapshotFactory.Create(document);
        }
        catch
        {
            await storage.DeleteAsync(stored.StorageKey, CancellationToken.None);
            throw;
        }
    }
}

