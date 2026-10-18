using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.ServiceRequests;

namespace AccountingOffice.Application.ServiceRequests;

public sealed class OpenServiceRequestHandler(
    IClientRepository clients,
    IServiceRequestRepository requests,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task<ServiceRequestSnapshot> HandleAsync(
        OpenServiceRequestCommand command,
        CancellationToken cancellationToken)
    {
        var client = await clients.GetAsync(command.ClientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        if (!client.Contacts.Any(
                contact => contact.Id == command.ContactId && contact.IsActive))
        {
            throw new DomainAuthorizationException(
                "A identidade não está vinculada a um contato ativo deste cliente.");
        }

        var request = ServiceRequest.Open(
            client.OfficeId,
            client.Id,
            command.ContactId,
            new OpenServiceRequestData(
                command.Type,
                command.Priority,
                command.Title,
                command.Description),
            clock.UtcNow);
        await requests.AddAsync(request, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceRequestSnapshotFactory.Create(request);
    }
}
