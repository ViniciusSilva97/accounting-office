using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Routines;

public sealed partial class FiscalRoutineService : IFiscalRoutineDependencyService
{
    public async Task<FiscalDependencies> ReadDependenciesAsync(Guid actorId, Guid clientId, DateOnly period, int page, CancellationToken ct)
    {
        var client = await DependencyClientAsync(actorId, clientId, false, ct);
        EnsureMonthlyPeriod(period);
        if (page is < 1 or > 10000) throw new DomainValidationException("Página inválida.");
        var routine = await Find(client, period).AsNoTracking().SingleOrDefaultAsync(ct)
            ?? throw new DomainNotFoundException("Inicie a rotina desta competência.");
        var query = from link in db.Set<FiscalRoutineDependency>().AsNoTracking()
            join prerequisite in db.Set<FiscalRoutine>().AsNoTracking() on link.PrerequisiteId equals prerequisite.Id
            where link.RoutineId == routine.Id && link.OfficeId == client.OfficeId && link.ClientId == clientId
            select new { Link = link, Complete = prerequisite.CompletedSteps == prerequisite.TotalSteps };
        var blocked = await query.CountAsync(x => x.Link.CancelledAt == null && !x.Complete, ct);
        var rows = await query.OrderByDescending(x => x.Link.CreatedAt).ThenByDescending(x => x.Link.Id)
            .Skip((page - 1) * 50).Take(51).ToArrayAsync(ct);
        var people = rows.SelectMany(x => new[] { (Guid?)x.Link.CreatedById, x.Link.CancelledById })
            .Where(x => x.HasValue).Select(x => x!.Value).Distinct().ToArray();
        var names = await db.TeamMembers.AsNoTracking().Where(x => x.OfficeId == client.OfficeId && people.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.FullName, ct);
        var actor = await db.TeamMembers.AsNoTracking().SingleAsync(x => x.Id == actorId, ct);
        return new(client.LegalName, actor.Role != TeamRole.Viewer && !routine.IsComplete, blocked,
            rows.Take(50).Select(x => new FiscalDependencyRow(x.Link, x.Complete,
                names.GetValueOrDefault(x.Link.CreatedById) ?? "Membro indisponível",
                x.Link.CancelledById is { } id ? names.GetValueOrDefault(id) ?? "Membro indisponível" : null)).ToArray(), page, rows.Length > 50);
    }

    public async Task AddDependencyAsync(Guid actorId, Guid clientId, DateOnly period, Guid id,
        DateOnly prerequisitePeriod, string reason, CancellationToken ct)
    {
        await DependencyClientAsync(actorId, clientId, true, ct);
        EnsureMonthlyPeriod(period); EnsureMonthlyPeriod(prerequisitePeriod);
        if (id == Guid.Empty || prerequisitePeriod >= period)
            throw new DomainValidationException("Informe uma competência anterior e um formulário válido.");
        var normalized = FiscalRoutineDependency.NormalizeReason(reason);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var key = $"fiscal-dependency:{id:D}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
        await LockAsync(clientId, period, ct);
        var client = await DependencyClientAsync(actorId, clientId, true, ct);
        var routine = await DependencyRoutineAsync(client, period, ct);
        var existing = await db.Set<FiscalRoutineDependency>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (existing is not null)
        {
            if (existing.RoutineId != routine.Id || existing.CreatedById != actorId
                || existing.PrerequisitePeriod != prerequisitePeriod || existing.Reason != normalized || existing.CancelledAt.HasValue)
                throw new DomainConflictException("Atualize o formulário antes de registrar outra dependência.");
            await transaction.CommitAsync(ct); return;
        }
        if (routine.IsComplete) throw new DomainConflictException("A rotina já foi liberada; preserve suas dependências.");
        var prerequisite = await Find(client, prerequisitePeriod).AsNoTracking().SingleOrDefaultAsync(ct)
            ?? throw new DomainNotFoundException("Inicie a rotina anterior antes de vinculá-la.");
        if (await db.Set<FiscalRoutineDependency>().AnyAsync(x => x.RoutineId == routine.Id
            && x.PrerequisiteId == prerequisite.Id && x.CancelledAt == null, ct))
            throw new DomainConflictException("Esta competência já é uma dependência ativa.");
        if (await db.Set<FiscalRoutineDependency>().CountAsync(x => x.RoutineId == routine.Id && x.CancelledAt == null, ct) >= 20)
            throw new DomainValidationException("São permitidas até 20 dependências ativas por rotina.");
        var link = new FiscalRoutineDependency(id, client.OfficeId, clientId, routine.Id, period,
            prerequisite.Id, prerequisitePeriod, actorId, normalized, clock.UtcNow);
        db.Add(link);
        DependencyAudit(actorId, link, "fiscal_routine.dependency_added", normalized);
        await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
    }

    public async Task CancelDependencyAsync(Guid actorId, Guid clientId, DateOnly period, Guid id, string reason, CancellationToken ct)
    {
        await DependencyClientAsync(actorId, clientId, true, ct);
        EnsureMonthlyPeriod(period);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(clientId, period, ct);
        var client = await DependencyClientAsync(actorId, clientId, true, ct);
        var routine = await DependencyRoutineAsync(client, period, ct);
        var link = await db.Set<FiscalRoutineDependency>().SingleOrDefaultAsync(x => x.Id == id
            && x.RoutineId == routine.Id && x.OfficeId == client.OfficeId && x.ClientId == clientId, ct)
            ?? throw new DomainNotFoundException("Dependência não encontrada nesta competência.");
        await db.Entry(link).ReloadAsync(ct);
        // Retries of an already committed cancellation remain safe even after final release.
        if (routine.IsComplete && !link.CancelledAt.HasValue)
            throw new DomainConflictException("A rotina já foi liberada; preserve suas dependências.");
        if (link.Cancel(actorId, reason, clock.UtcNow))
        {
            DependencyAudit(actorId, link, "fiscal_routine.dependency_cancelled", link.CancellationReason!);
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    private async Task<Client> DependencyClientAsync(Guid actorId, Guid clientId, bool write, CancellationToken ct)
    {
        var actor = await db.TeamMembers.AsNoTracking().SingleOrDefaultAsync(x => x.Id == actorId && x.IsActive, ct)
            ?? throw new DomainAuthorizationException("Membro do escritório indisponível.");
        if (write && actor.Role == TeamRole.Viewer) throw new DomainAuthorizationException("Perfil de consulta não altera rotinas.");
        return await db.Clients.AsNoTracking().SingleOrDefaultAsync(x => x.Id == clientId && x.OfficeId == actor.OfficeId
            && (actor.Role == TeamRole.Admin || db.ClientAssignments.Any(a => a.ClientId == clientId
                && a.UserId == actorId && a.RevokedAt == null)), ct)
            ?? throw new DomainAuthorizationException("Cliente indisponível na carteira atual.");
    }

    private async Task<FiscalRoutine> DependencyRoutineAsync(Client client, DateOnly period, CancellationToken ct)
    {
        var routine = await Find(client, period).SingleOrDefaultAsync(ct)
            ?? throw new DomainNotFoundException("Inicie a rotina desta competência.");
        await db.Entry(routine).ReloadAsync(ct);
        return routine;
    }

    private void DependencyAudit(Guid actorId, FiscalRoutineDependency link, string action, string reason) =>
        db.AuditEvents.Add(new AuditEvent(link.OfficeId, actorId, link.ClientId, action, nameof(FiscalRoutine), link.RoutineId,
            new { dependencyId = link.Id, period = link.Period, prerequisitePeriod = link.PrerequisitePeriod, reason }, clock.UtcNow));

    private async Task EnsureDependenciesReleasedAsync(FiscalRoutine routine, CancellationToken ct)
    {
        var blocked = await (from link in db.Set<FiscalRoutineDependency>().AsNoTracking()
            join prerequisite in db.Set<FiscalRoutine>().AsNoTracking() on link.PrerequisiteId equals prerequisite.Id
            where link.OfficeId == routine.OfficeId && link.ClientId == routine.ClientId && link.RoutineId == routine.Id
                && link.CancelledAt == null && prerequisite.CompletedSteps < prerequisite.TotalSteps
            select link.Id).AnyAsync(ct);
        if (blocked) throw new DomainValidationException("Libere as competências anteriores vinculadas ou cancele a dependência com justificativa.");
    }
}
