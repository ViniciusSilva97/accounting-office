using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.ServiceRequests;

namespace AccountingOffice.Application.ServiceRequests;

public sealed record OpenOfficeAdmissionCommand(
    Guid ActorId, Guid ClientId, OfficeIntakeChannel Channel, AdmissionIntakeData Admission);

public sealed class OpenOfficeAdmissionHandler(
    IClientRepository clients,
    ITeamMemberRepository members,
    IServiceRequestRepository requests,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task<Guid> HandleAsync(OpenOfficeAdmissionCommand command, CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(command.ActorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(command.ClientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        client.EnsureCanChange(actor);

        var request = ServiceRequest.OpenOfficeAdmission(client.OfficeId, client.Id, actor, command.Channel,
            command.Admission, clock.UtcNow);
        await requests.AddAsync(request, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return request.Id;
    }
}
