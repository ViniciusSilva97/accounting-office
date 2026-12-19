using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.ServiceRequests;

namespace AccountingOffice.Application.ServiceRequests;

public sealed record OpenOfficeAdmissionCommand(
    Guid ActorId, Guid ClientId, OfficeIntakeChannel Channel, AdmissionIntakeData Admission);

public sealed record OpenOfficeFiscalRequestCommand(
    Guid ActorId, Guid ClientId, OfficeIntakeChannel Channel, string Title, string Description);

public sealed class OpenOfficeRequestHandler(
    IClientRepository clients,
    ITeamMemberRepository members,
    IServiceRequestRepository requests,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public Task<Guid> HandleAsync(OpenOfficeAdmissionCommand command, CancellationToken cancellationToken) =>
        OpenAsync(command.ActorId, command.ClientId,
            (officeId, actor, now) => ServiceRequest.OpenOfficeAdmission(officeId, command.ClientId, actor,
                command.Channel, command.Admission, now), cancellationToken);

    public Task<Guid> HandleAsync(OpenOfficeFiscalRequestCommand command, CancellationToken cancellationToken) =>
        OpenAsync(command.ActorId, command.ClientId,
            (officeId, actor, now) => ServiceRequest.OpenOfficeFiscal(officeId, command.ClientId, actor,
                command.Channel, command.Title, command.Description, now), cancellationToken);

    private async Task<Guid> OpenAsync(
        Guid actorId, Guid clientId,
        Func<Guid, TeamMember, DateTimeOffset, ServiceRequest> create,
        CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(actorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(clientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        client.EnsureCanChange(actor);

        var request = create(client.OfficeId, actor, clock.UtcNow);
        await requests.AddAsync(request, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return request.Id;
    }
}
