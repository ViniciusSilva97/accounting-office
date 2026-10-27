using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Offices;

namespace AccountingOffice.Application.Clients;

public sealed class BootstrapOfficeHandler(
    IOfficeRepository offices,
    ITeamMemberRepository members,
    IAuditRepository audit,
    IIdentityProvisioner identity,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task<BootstrapOfficeResult> HandleAsync(
        BootstrapOfficeCommand command,
        CancellationToken cancellationToken)
    {
        if (await members.AnyAsync(cancellationToken))
        {
            throw new DomainConflictException("O escritório já foi inicializado.");
        }

        var now = clock.UtcNow;
        var office = new Office(
            command.LegalName,
            command.TradeName,
            command.TaxId,
            command.OfficeEmail,
            now);
        var admin = new TeamMember(
            office.Id,
            command.AdminEmail,
            command.AdminName,
            TeamRole.Admin,
            now);

        await offices.AddAsync(office, cancellationToken);
        await members.AddAsync(admin, cancellationToken);
        await audit.AddAsync(
            new AuditEvent(
                office.Id,
                admin.Id,
                null,
                "office.bootstrapped",
                "offices.office",
                office.Id,
                new { admin_id = admin.Id },
                now),
            cancellationToken);
        await identity.CreateAsync(
            admin.Id,
            office.Id,
            admin.Email,
            admin.FullName,
            admin.Role,
            command.AdminPassword,
            cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new BootstrapOfficeResult(office.Id, admin.Id);
    }
}

