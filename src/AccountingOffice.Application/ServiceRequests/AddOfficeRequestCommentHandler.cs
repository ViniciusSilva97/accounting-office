using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.ServiceRequests;

namespace AccountingOffice.Application.ServiceRequests;

public sealed class AddOfficeRequestCommentHandler(
    IClientRepository clients,
    ITeamMemberRepository members,
    IServiceRequestRepository requests,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task<ServiceRequestSnapshot> HandleAsync(
        AddOfficeRequestCommentCommand command,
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

        request.AddComment(
            ServiceRequestActorKind.OfficeMember,
            actor.Id,
            command.Message,
            clock.UtcNow);
        requests.AddActivity(request.Activities.Last());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceRequestSnapshotFactory.Create(request);
    }
}

