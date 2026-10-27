using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.Clients;

public sealed class AddClientContactHandler(
    IClientRepository clients,
    ITeamMemberRepository members,
    IAuditRepository audit,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task<ClientSnapshot> HandleAsync(
        AddClientContactCommand command,
        CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(command.ActorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(command.ClientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");

        var contact = client.AddContact(
            actor,
            new ClientContactData(
                command.FullName,
                command.Email,
                command.Phone,
                command.Role),
            clock.UtcNow);
        await clients.AddContactAsync(contact, cancellationToken);

        foreach (var domainEvent in client.PullDomainEvents())
        {
            await audit.AddAsync(AuditEventFactory.Create(domainEvent), cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ClientSnapshotFactory.Create(client);
    }
}

