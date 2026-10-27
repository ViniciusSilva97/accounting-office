using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Documents;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.ServiceRequests;

namespace AccountingOffice.Application.ServiceRequests;

public sealed class UploadOfficeRequestDocumentHandler(
    IClientRepository clients,
    ITeamMemberRepository members,
    IServiceRequestRepository requests,
    IClientDocumentRepository documents,
    IClientDocumentStorage storage,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task<UploadOfficeRequestDocumentResult> HandleAsync(
        UploadOfficeRequestDocumentCommand command,
        CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(command.ActorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(command.ClientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        client.EnsureCanChange(actor);
        var request = await requests.GetAsync(command.RequestId, cancellationToken)
            ?? throw new DomainNotFoundException("Solicitação não encontrada.");
        if (request.ClientId != client.Id || request.OfficeId != client.OfficeId)
        {
            throw new DomainAuthorizationException(
                "A solicitação não pertence ao cliente informado.");
        }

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

            var link = request.LinkDocument(
                ServiceRequestActorKind.OfficeMember,
                actor.Id,
                document.Id,
                ServiceRequestDocumentRole.Deliverable,
                now);

            await documents.AddAsync(document, cancellationToken);
            requests.AddDocumentLink(link);
            requests.AddActivity(request.Activities.Last());
            await unitOfWork.SaveChangesAsync(cancellationToken);

            return new UploadOfficeRequestDocumentResult(
                ServiceRequestSnapshotFactory.Create(request),
                ClientDocumentSnapshotFactory.Create(document));
        }
        catch
        {
            await storage.DeleteAsync(stored.StorageKey, CancellationToken.None);
            throw;
        }
    }
}

