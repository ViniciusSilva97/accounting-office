using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Routines;

public sealed class FiscalRoutineService(
    AccountingOfficeDbContext db,
    IClientRepository clients,
    ITeamMemberRepository members,
    IApplicationClock clock) : IFiscalRoutineService
{
    public async Task<FiscalRoutine?> GetAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct)
    {
        var client = await AuthorizeAsync(actorId, clientId, write: false, ct);
        return await Find(client, period).AsNoTracking().SingleOrDefaultAsync(ct);
    }

    public async Task StartAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(clientId, period, ct);
        var client = await AuthorizeAsync(actorId, clientId, write: true, ct);
        if (!await Find(client, period).AnyAsync(ct))
        {
            var routine = new FiscalRoutine(client.OfficeId, client.Id, period);
            db.Set<FiscalRoutine>().Add(routine);
            db.AuditEvents.Add(new AuditEvent(client.OfficeId, actorId, client.Id,
                "fiscal_routine.started", nameof(FiscalRoutine), routine.Id, new { period }, clock.UtcNow));
            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }

    public async Task CompleteAsync(Guid actorId, Guid clientId, DateOnly period, FiscalRoutineStep step, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(clientId, period, ct);
        var client = await AuthorizeAsync(actorId, clientId, write: true, ct);
        var routine = await Find(client, period).SingleOrDefaultAsync(ct)
            ?? throw new DomainNotFoundException("Inicie a rotina desta competência.");

        if (routine.Complete(step))
        {
            db.AuditEvents.Add(new AuditEvent(client.OfficeId, actorId, client.Id,
                "fiscal_routine.step_completed", nameof(FiscalRoutine), routine.Id,
                new { period, step = step.ToString() }, clock.UtcNow));
            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }

    private IQueryable<FiscalRoutine> Find(Client client, DateOnly period) =>
        db.Set<FiscalRoutine>().Where(routine =>
            routine.OfficeId == client.OfficeId && routine.ClientId == client.Id && routine.Period == period);

    private async Task<Client> AuthorizeAsync(Guid actorId, Guid clientId, bool write, CancellationToken ct)
    {
        var actor = await members.GetAsync(actorId, ct)
            ?? throw new DomainAuthorizationException("Membro do escritório indisponível.");
        var client = await clients.GetAsync(clientId, ct)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");

        if (write)
            client.EnsureCanChange(actor);
        else
            client.EnsureCanView(actor);

        return client;
    }

    private Task LockAsync(Guid clientId, DateOnly period, CancellationToken ct)
    {
        var key = FormattableString.Invariant($"fiscal-routine:{clientId:D}:{period.DayNumber}");
        return db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
    }
}
