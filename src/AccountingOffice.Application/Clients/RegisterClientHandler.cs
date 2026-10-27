using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.Clients;

public sealed class RegisterClientHandler(
    IClientRepository clients,
    ITeamMemberRepository members,
    IAuditRepository audit,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task<ClientSnapshot> HandleAsync(
        RegisterClientCommand command,
        CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(command.ActorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var responsible = command.ResponsibleId is null
            ? actor
            : await members.GetAsync(command.ResponsibleId.Value, cancellationToken)
                ?? throw new DomainNotFoundException("Responsável pelo cliente não encontrado.");

        var data = new ClientRegistrationData(
            command.EntityType,
            command.TaxId,
            command.LegalName,
            command.TradeName,
            command.ServiceScope,
            command.Email,
            command.Phone,
            command.StartOfService);
        var normalizedTaxId = DocumentNumber.ForEntity(
            command.TaxId,
            command.EntityType == EntityType.Company);

        if (await clients.TaxIdExistsAsync(
                actor.OfficeId,
                command.EntityType,
                normalizedTaxId,
                cancellationToken))
        {
            throw new DomainConflictException(
                "Já existe um cliente com este documento no escritório.");
        }

        var client = Client.Register(
            actor,
            responsible,
            data,
            clock.Today("America/Sao_Paulo"),
            clock.UtcNow);

        await clients.AddAsync(client, cancellationToken);
        foreach (var domainEvent in client.PullDomainEvents())
        {
            await audit.AddAsync(AuditEventFactory.Create(domainEvent), cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ClientSnapshotFactory.Create(client);
    }
}

