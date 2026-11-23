using System.Text.Json;
using AccountingOffice.Application.Offices;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Routines;

public sealed partial class FiscalRoutineService : IFiscalRoutineSlaService
{
    public async Task<FiscalSlaDetail> ReadSlaAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct)
    {
        var client = await DependencyClientAsync(actorId, clientId, false, ct); EnsureMonthlyPeriod(period);
        var routine = await Find(client, period).AsNoTracking().SingleOrDefaultAsync(ct)
            ?? throw new DomainNotFoundException("Inicie a rotina desta competência.");
        var timezoneId = await db.Offices.AsNoTracking().Where(x => x.Id == client.OfficeId).Select(x => x.Timezone).SingleAsync(ct);
        var zone = OfficeTimeZoneResolver.Resolve(timezoneId);
        var sla = await db.Set<FiscalRoutineSla>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == routine.Id, ct);
        var entries = sla is null ? [] : await db.AuditEvents.FromSqlInterpolated($"""
            SELECT * FROM audit_events WHERE "OfficeId" = {client.OfficeId} AND "ClientId" = {clientId}
                AND "ObjectType" = 'FiscalRoutineSla' AND "ObjectId" = {routine.Id} AND "Action" = 'fiscal_sla.changed'
            ORDER BY (("MetadataJson"->'After'->>'Version')::integer) DESC, "Id" DESC LIMIT 20
            """).AsNoTracking().ToArrayAsync(ct);
        var people = entries.Select(x => x.ActorId).Distinct().ToArray();
        var names = await db.TeamMembers.AsNoTracking().Where(x => x.OfficeId == client.OfficeId && people.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.FullName, ct);
        var actor = await db.TeamMembers.AsNoTracking().SingleAsync(x => x.Id == actorId, ct);
        return new(client.LegalName, timezoneId, zone, sla, sla?.Status(clock.UtcNow),
            !routine.IsComplete && actor.Role != TeamRole.Viewer,
            entries.Select(x => new FiscalSlaHistory(x.OccurredAt, names.GetValueOrDefault(x.ActorId) ?? "Membro indisponível",
                JsonSerializer.Deserialize<FiscalSlaAudit>(x.MetadataJson)!)).ToArray());
    }

    public async Task PlanSlaAsync(Guid actorId, Guid clientId, DateOnly period, int version,
        string localDeadline, string expectedTimezoneId, string reason, CancellationToken ct)
    {
        await DependencyClientAsync(actorId, clientId, true, ct); EnsureMonthlyPeriod(period);
        var normalized = FiscalRoutineSla.NormalizeReason(reason);
        await using var tx = await db.Database.BeginTransactionAsync(ct); await LockAsync(clientId, period, ct);
        var client = await DependencyClientAsync(actorId, clientId, true, ct);
        var routine = await DependencyRoutineAsync(client, period, ct);
        var timezoneId = await db.Offices.AsNoTracking().Where(x => x.Id == client.OfficeId).Select(x => x.Timezone).SingleAsync(ct);
        if (expectedTimezoneId != timezoneId) throw new DomainConflictException("O fuso do escritório mudou. Consulte novamente o SLA.");
        var dueAt = OfficeLocalTime.ParseMinute(localDeadline, OfficeTimeZoneResolver.Resolve(timezoneId));
        var sla = await CurrentSlaAsync(routine.Id, ct);
        if (sla is not null && version >= 0 && version == sla.Version - 1 && sla.UpdatedById == actorId
            && !sla.IsCancelled && !sla.ReleasedAt.HasValue && sla.DueAt == dueAt && sla.TimezoneId == timezoneId && sla.Reason == normalized)
        { await tx.CommitAsync(ct); return; }
        if (version < 0 || (sla?.Version ?? 0) != version) throw new DomainConflictException("O SLA mudou. Consulte a versão atual.");
        if (routine.IsComplete) throw new DomainConflictException("A rotina já foi liberada; preserve o compromisso e o resultado.");
        var before = sla is null ? null : SlaSnapshot(sla);
        var changed = sla is null;
        if (sla is null)
        {
            sla = new(routine.Id, client.OfficeId, clientId, actorId, dueAt, timezoneId, normalized, clock.UtcNow);
            db.Add(sla);
        }
        else changed = sla.Plan(actorId, dueAt, timezoneId, normalized, clock.UtcNow);
        if (changed) { SlaAudit(actorId, sla, before); await db.SaveChangesAsync(ct); }
        await tx.CommitAsync(ct);
    }

    public async Task CancelSlaAsync(Guid actorId, Guid clientId, DateOnly period, int version, string reason, CancellationToken ct)
    {
        await DependencyClientAsync(actorId, clientId, true, ct); EnsureMonthlyPeriod(period);
        var normalized = FiscalRoutineSla.NormalizeReason(reason);
        await using var tx = await db.Database.BeginTransactionAsync(ct); await LockAsync(clientId, period, ct);
        var client = await DependencyClientAsync(actorId, clientId, true, ct);
        var routine = await DependencyRoutineAsync(client, period, ct);
        var sla = await CurrentSlaAsync(routine.Id, ct) ?? throw new DomainNotFoundException("Nenhum SLA registrado nesta competência.");
        if (version >= 0 && version == sla.Version - 1 && sla.IsCancelled && sla.UpdatedById == actorId && sla.Reason == normalized)
        { await tx.CommitAsync(ct); return; }
        if (version < 0 || version != sla.Version) throw new DomainConflictException("O SLA mudou. Consulte a versão atual.");
        if (routine.IsComplete) throw new DomainConflictException("A rotina já foi liberada; preserve seu SLA.");
        var before = SlaSnapshot(sla);
        if (sla.Cancel(actorId, normalized, clock.UtcNow)) { SlaAudit(actorId, sla, before); await db.SaveChangesAsync(ct); }
        await tx.CommitAsync(ct);
    }

    private async Task<FiscalRoutineSla?> CurrentSlaAsync(Guid id, CancellationToken ct)
    {
        var sla = await db.Set<FiscalRoutineSla>().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (sla is not null) await db.Entry(sla).ReloadAsync(ct);
        return sla;
    }
    private async Task RecordSlaReleaseAsync(FiscalRoutine routine, Guid actorId, CancellationToken ct)
    {
        var sla = await CurrentSlaAsync(routine.Id, ct);
        if (sla is null) return;
        var before = SlaSnapshot(sla);
        if (sla.Release(actorId, clock.UtcNow)) SlaAudit(actorId, sla, before);
    }
    private static FiscalSlaSnapshot SlaSnapshot(FiscalRoutineSla sla) =>
        new(sla.Version, sla.DueAt, sla.TimezoneId, sla.IsCancelled, sla.ReleasedAt, sla.ReleasedById);
    private void SlaAudit(Guid actorId, FiscalRoutineSla sla, FiscalSlaSnapshot? before) =>
        db.AuditEvents.Add(new AuditEvent(sla.OfficeId, actorId, sla.ClientId, "fiscal_sla.changed", nameof(FiscalRoutineSla),
            sla.Id, new FiscalSlaAudit(before, SlaSnapshot(sla), sla.Reason), clock.UtcNow));
}
