using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Offices;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Routines;

public sealed class FiscalMetricsQuery(AccountingOfficeDbContext db, IApplicationClock clock) : IFiscalMetricsQuery
{
    public async Task<FiscalMetricsSnapshot> ReadAsync(Guid actorId, DateOnly? period, int page, CancellationToken ct)
    {
        var actor = await db.TeamMembers.AsNoTracking().SingleOrDefaultAsync(x => x.Id == actorId && x.IsActive, ct)
            ?? throw new DomainAuthorizationException("Membro do escritório indisponível.");
        if (page is < 1 or > 10000) throw new DomainValidationException("Página inválida para os indicadores.");
        var timezoneId = await db.Offices.AsNoTracking().Where(x => x.Id == actor.OfficeId).Select(x => x.Timezone).SingleAsync(ct);
        var sampledAt = clock.UtcNow;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(sampledAt, OfficeTimeZoneResolver.Resolve(timezoneId)).DateTime);
        var month = period ?? new DateOnly(today.Year, today.Month, 1);
        if (month.Day != 1 || month == DateOnly.MinValue || month.Year > 9998)
            throw new DomainValidationException("Informe uma competência mensal válida.");
        // PostgreSQL binds timestamp parameters at microsecond precision. Round up only the
        // evaluation parameter so a sub-microsecond instant after an exact deadline stays overdue.
        var remainder = sampledAt.UtcTicks % 10;
        var evaluationAt = remainder == 0 ? sampledAt : sampledAt.AddTicks(10 - remainder);
        // One row per authorized client, then PostgreSQL aggregates before materialization.
        // Any() on assignments prevents counting a client more than once.
        var groups = await (from client in db.Clients.AsNoTracking()
            where client.OfficeId == actor.OfficeId && db.TeamMembers.Any(current => current.Id == actorId
                && current.IsActive && current.OfficeId == client.OfficeId && (current.Role == TeamRole.Admin
                    || db.ClientAssignments.Any(a => a.ClientId == client.Id && a.UserId == actorId && a.RevokedAt == null)))
            join routine in db.Set<FiscalRoutine>().AsNoTracking().Where(x => x.OfficeId == actor.OfficeId && x.Period == month)
                on client.Id equals routine.ClientId into routines
            from routine in routines.DefaultIfEmpty()
            join sla in db.Set<FiscalRoutineSla>().AsNoTracking().Where(x => x.OfficeId == actor.OfficeId)
                on routine.Id equals sla.Id into slas
            from sla in slas.DefaultIfEmpty()
            join member in db.TeamMembers.AsNoTracking().Where(x => x.OfficeId == actor.OfficeId)
                on routine.AssigneeId equals (Guid?)member.Id into members
            from member in members.DefaultIfEmpty()
            where routine != null || client.Status == ClientStatus.Active || client.Status == ClientStatus.Onboarding
            group new { Routine = routine, Sla = sla } by new
            {
                Started = routine != null,
                AssigneeId = routine == null ? null : routine.AssigneeId,
                Name = member == null ? null : member.FullName,
                Active = member != null && member.IsActive,
            } into g
            select new MetricsGroup(g.Key.Started, g.Key.AssigneeId, g.Key.Name, g.Key.Active, g.Count(),
                g.Count(x => x.Routine != null && x.Routine.CompletedSteps == x.Routine.TotalSteps),
                g.Count(x => x.Routine != null && x.Routine.CompletedSteps < x.Routine.TotalSteps && x.Routine.DueDate < today),
                g.Count(x => x.Routine != null && x.Routine.CompletedSteps < x.Routine.TotalSteps && x.Routine.DueDate == today),
                g.Count(x => x.Routine != null && x.Routine.CompletedSteps < x.Routine.TotalSteps && x.Routine.DueDate == null),
                g.Count(x => x.Routine != null && x.Sla == null),
                g.Count(x => x.Sla != null && !x.Sla.IsCancelled && x.Sla.ReleasedAt == null && x.Sla.DueAt >= evaluationAt),
                g.Count(x => x.Sla != null && !x.Sla.IsCancelled && x.Sla.ReleasedAt == null && x.Sla.DueAt < evaluationAt),
                g.Count(x => x.Sla != null && !x.Sla.IsCancelled && x.Sla.ReleasedAt != null && x.Sla.ReleasedAt <= x.Sla.DueAt),
                g.Count(x => x.Sla != null && !x.Sla.IsCancelled && x.Sla.ReleasedAt != null && x.Sla.ReleasedAt > x.Sla.DueAt),
                g.Count(x => x.Sla != null && x.Sla.IsCancelled)))
            .ToArrayAsync(ct);
        var started = groups.Where(x => x.Started).ToArray();
        var completed = started.Sum(x => x.Completed);
        var startedCount = started.Sum(x => x.Count);
        var totals = new FiscalMetricsTotals(groups.Sum(x => x.Count), groups.Where(x => !x.Started).Sum(x => x.Count),
            startedCount, completed, startedCount - completed, started.Sum(x => x.Overdue), started.Sum(x => x.DueToday),
            started.Sum(x => x.WithoutDeadline), started.Where(x => x.AssigneeId == null).Sum(x => x.Count - x.Completed));
        var slaTotals = new FiscalSlaMetrics(started.Sum(x => x.WithoutSla), started.Sum(x => x.SlaTracking),
            started.Sum(x => x.SlaOverdue), started.Sum(x => x.Met), started.Sum(x => x.Breached), started.Sum(x => x.Cancelled));
        // Only aggregated responsibility groups enter memory; never individual client/routine rows.
        var ordered = started.Select(x => new FiscalMetricsResponsibility(x.AssigneeId,
                x.AssigneeId is null ? "Sem responsável" : x.Name ?? "Responsável indisponível", x.Active,
                x.Count, x.Completed, x.Count - x.Completed, x.Overdue, x.DueToday, x.WithoutDeadline))
            .OrderByDescending(x => x.Open).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.AssigneeId).ToArray();
        return new(month, today, sampledAt, timezoneId, totals, ordered.Skip((page - 1) * 50).Take(50).ToArray(),
            page, ordered.Length > page * 50, ordered.Length, slaTotals);
    }
    private sealed record MetricsGroup(bool Started, Guid? AssigneeId, string? Name, bool Active, int Count,
        int Completed, int Overdue, int DueToday, int WithoutDeadline, int WithoutSla, int SlaTracking,
        int SlaOverdue, int Met, int Breached, int Cancelled);
}
