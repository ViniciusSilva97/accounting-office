using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Notifications;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Routines;

public sealed class FiscalDeadlineAlertService(AccountingOfficeDbContext db,
    IClientRepository clients, ITeamMemberRepository members, IOfficeRepository offices, IApplicationClock clock)
{
    public async Task<IReadOnlyList<Guid>> ListCandidatesAsync(int batchSize, CancellationToken ct)
    {
        var officeItems = await db.Offices.AsNoTracking().OrderBy(office => office.Id)
            .Select(office => new { office.Id, office.Timezone }).ToArrayAsync(ct);
        var result = new List<Guid>();
        var stepCount = Enum.GetValues<FiscalRoutineStep>().Length;
        foreach (var office in officeItems)
        {
            var today = clock.Today(office.Timezone);
            var ids = await (
                from routine in db.Set<FiscalRoutine>().AsNoTracking()
                join client in db.Clients.AsNoTracking() on routine.ClientId equals client.Id
                join member in db.TeamMembers.AsNoTracking() on routine.AssigneeId equals (Guid?)member.Id
                where routine.OfficeId == office.Id && client.OfficeId == office.Id && member.OfficeId == office.Id
                    && routine.CompletedSteps < stepCount && routine.DueDate <= today
                    && (client.Status == ClientStatus.Active || client.Status == ClientStatus.Onboarding)
                    && member.IsActive && member.Role != TeamRole.Viewer
                    && (member.Role == TeamRole.Admin || db.ClientAssignments.Any(assignment =>
                        assignment.ClientId == client.Id && assignment.UserId == member.Id && assignment.RevokedAt == null))
                    && !db.InternalNotifications.Any(notification =>
                        notification.OfficeId == office.Id && notification.RecipientId == member.Id
                        && notification.ReferenceId == routine.Id && notification.FiscalDueDate == routine.DueDate
                        && notification.Type == (routine.DueDate == today
                            ? InternalNotificationType.FiscalRoutineDueToday : InternalNotificationType.FiscalRoutineOverdue))
                orderby routine.DueDate, routine.Id
                select routine.Id).Take(Math.Clamp(batchSize, 1, 100)).ToArrayAsync(ct);
            result.AddRange(ids);
        }
        return result;
    }

    public async Task<bool> ProcessAsync(Guid routineId, CancellationToken ct)
    {
        var reference = await db.Set<FiscalRoutine>().AsNoTracking()
            .Where(routine => routine.Id == routineId)
            .Select(routine => new { routine.ClientId, routine.Period }).SingleOrDefaultAsync(ct);
        if (reference is null)
            return false;

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var key = FormattableString.Invariant($"fiscal-routine:{reference.ClientId:D}:{reference.Period.DayNumber}");
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
        var routine = await db.Set<FiscalRoutine>().AsNoTracking().SingleAsync(item => item.Id == routineId, ct);
        if (routine.IsComplete || routine.DueDate is null || routine.AssigneeId is not { } assigneeId)
            return false;
        var office = await offices.GetAsync(routine.OfficeId, ct);
        if (office is null)
            return false;
        var today = clock.Today(office.Timezone);
        if (routine.DueDate > today)
            return false;
        var client = await clients.GetAsync(routine.ClientId, ct);
        var member = await members.GetAsync(assigneeId, ct);
        if (client is null || member is null || client.OfficeId != routine.OfficeId
            || client.Status is not ClientStatus.Active and not ClientStatus.Onboarding || !client.CanChange(member))
            return false;

        var notification = InternalNotification.CreateFiscalDeadlineAlert(routine, assigneeId, today, clock.UtcNow);
        var type = notification.Type.ToString();
        var written = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO internal_notifications
                ("Id", "OfficeId", "RecipientId", "ClientId", "Type", "ReferenceId", "CreatedAt", "FiscalPeriod", "FiscalDueDate")
            VALUES ({notification.Id}, {notification.OfficeId}, {notification.RecipientId}, {notification.ClientId},
                {type}, {notification.ReferenceId}, {notification.CreatedAt}, {notification.FiscalPeriod}, {notification.FiscalDueDate})
            ON CONFLICT ("OfficeId", "RecipientId", "ReferenceId", "Type", "FiscalDueDate")
                WHERE "FiscalDueDate" IS NOT NULL DO NOTHING
            """, ct);
        await transaction.CommitAsync(ct);
        return written > 0;
    }
}
