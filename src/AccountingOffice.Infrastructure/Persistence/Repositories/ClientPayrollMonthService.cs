using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Payroll;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Payroll;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Repositories;

internal sealed class ClientPayrollMonthService(
    AccountingOfficeDbContext db,
    IClientRepository clients,
    ITeamMemberRepository members,
    IApplicationClock clock) : IClientPayrollMonthService
{
    public async Task<IReadOnlyList<PayrollMonthSnapshot>> ListAsync(
        Guid actorId, Guid clientId, CancellationToken cancellationToken)
    {
        var (actor, client) = await LoadAccessAsync(actorId, clientId, cancellationToken);
        client.EnsureCanView(actor);
        return await (
            from month in db.Set<PayrollMonth>().AsNoTracking()
            join opener in db.TeamMembers.AsNoTracking() on month.OpenedById equals opener.Id
            join processor in db.TeamMembers.AsNoTracking() on month.ProcessedById equals (Guid?)processor.Id into processors
            from processor in processors.DefaultIfEmpty()
            where month.ClientId == client.Id
            orderby month.Period descending
            select new PayrollMonthSnapshot(month.Period, opener.FullName, month.OpenedAt,
                processor == null ? null : processor.FullName, month.ProcessedAt, month.ExternalReference))
            .ToArrayAsync(cancellationToken);
    }

    public async Task<bool> OpenAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken cancellationToken)
    {
        ValidatePeriod(period);
        var (actor, client) = await LoadAccessAsync(actorId, clientId, cancellationToken);
        client.EnsureCanChange(actor);
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO payroll_months ("ClientId", "Period", "OpenedById", "OpenedAt")
            VALUES ({client.Id}, {period}, {actor.Id}, {clock.UtcNow})
            ON CONFLICT ("ClientId", "Period") DO NOTHING
            """, cancellationToken);
        return inserted == 1;
    }

    public async Task<bool> RecordProcessingAsync(RecordPayrollProcessingCommand command, CancellationToken cancellationToken)
    {
        ValidatePeriod(command.Period);
        var (actor, client) = await LoadAccessAsync(command.ActorId, command.ClientId, cancellationToken);
        client.EnsureCanChange(actor);
        var reference = string.IsNullOrWhiteSpace(command.Reference) ? null : command.Reference.Trim();
        if (reference?.Length > 120)
        {
            throw new DomainValidationException("A referência do processamento deve ter no máximo 120 caracteres.");
        }

        var months = db.Set<PayrollMonth>().Where(row => row.ClientId == client.Id && row.Period == command.Period);
        var now = clock.UtcNow;
        var updated = await months.Where(row => row.ProcessedAt == null).ExecuteUpdateAsync(setters => setters
            .SetProperty(row => row.ProcessedAt, (DateTimeOffset?)now)
            .SetProperty(row => row.ProcessedById, (Guid?)actor.Id)
            .SetProperty(row => row.ExternalReference, reference), cancellationToken);
        if (updated == 1)
        {
            return true;
        }

        var existing = await months.AsNoTracking().SingleOrDefaultAsync(cancellationToken)
            ?? throw new DomainNotFoundException("Abra a competência antes de registrar o processamento.");
        if (existing.ExternalReference != reference)
        {
            throw new DomainConflictException("O processamento desta competência já foi registrado com outra referência.");
        }

        return false;
    }

    private async Task<(TeamMember Actor, Client Client)> LoadAccessAsync(
        Guid actorId, Guid clientId, CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(actorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(clientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        return (actor, client);
    }

    private static void ValidatePeriod(DateOnly period)
    {
        if (period.Day != 1)
        {
            throw new DomainValidationException("Informe uma competência mensal.");
        }
    }
}
