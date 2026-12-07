using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.ServiceRequests;

namespace AccountingOffice.Application.ServiceRequests;

public sealed class RequestServiceRequestApprovalHandler(
    IClientRepository clients,
    ITeamMemberRepository members,
    IServiceRequestRepository requests,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task<ServiceRequestSnapshot> HandleAsync(
        RequestServiceRequestApprovalCommand command,
        CancellationToken cancellationToken)
    {
        var (actor, request) = await LoadAsync(command.ActorId, command.ClientId, command.RequestId, cancellationToken);
        request.RequestApproval(actor, command.Message, clock.UtcNow);
        await SaveActivityAsync(request, cancellationToken);
        return ServiceRequestSnapshotFactory.Create(request);
    }

    public async Task RecordOfficeDecisionAsync(
        RecordOfficeApprovalDecisionCommand command, CancellationToken cancellationToken)
    {
        var (actor, request) = await LoadAsync(command.ActorId, command.ClientId, command.RequestId, cancellationToken);
        request.RecordOfficeApprovalDecision(actor, command.ExpectedApproval, command.Approved, command.ConfirmedBy,
            command.ConfirmedOn, command.Channel, command.EvidenceReference, clock.UtcNow);
        await SaveActivityAsync(request, cancellationToken);
    }

    private async Task<(TeamMember Actor, ServiceRequest Request)> LoadAsync(
        Guid actorId, Guid clientId, Guid requestId, CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(actorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(clientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        client.EnsureCanChange(actor);

        var request = await requests.GetAsync(requestId, cancellationToken)
            ?? throw new DomainNotFoundException("Solicitação não encontrada.");
        if (request.ClientId != client.Id || request.OfficeId != client.OfficeId)
        {
            throw new DomainAuthorizationException(
                "A solicitação não pertence ao cliente informado.");
        }

        return (actor, request);
    }

    private async Task SaveActivityAsync(ServiceRequest request, CancellationToken cancellationToken)
    {
        requests.AddActivity(request.Activities.Last());
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
