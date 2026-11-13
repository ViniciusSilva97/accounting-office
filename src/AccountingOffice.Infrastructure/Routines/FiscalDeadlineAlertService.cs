using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Notifications;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Infrastructure.Routines;

public sealed class FiscalDeadlineAlertService(AccountingOfficeDbContext db,
    IClientRepository clients, ITeamMemberRepository members, IOfficeRepository offices, IApplicationClock clock,
    IOptions<FiscalDeadlineAlertOptions> options)
{
    public async Task<IReadOnlyList<Guid>> ListCandidatesAsync(int batchSize, CancellationToken ct)
    {
        var officeItems = await db.Offices.AsNoTracking().OrderBy(office => office.Id)
            .Select(office => new { office.Id, office.Timezone }).ToArrayAsync(ct);
        var result = new List<Guid>();
        var stepCount = Enum.GetValues<FiscalRoutineStep>().Length;
        var escalateUnassigned = options.Value.EscalateUnassigned;
        foreach (var office in officeItems)
        {
            var today = clock.Today(office.Timezone);
            var ids = await (
                from routine in db.Set<FiscalRoutine>().AsNoTracking()
                join client in db.Clients.AsNoTracking() on routine.ClientId equals client.Id
                let eligibleAssignee = db.TeamMembers.Any(member =>
                    member.Id == routine.AssigneeId && member.OfficeId == office.Id && member.IsActive && member.Role != TeamRole.Viewer
                    && (member.Role == TeamRole.Admin || db.ClientAssignments.Any(assignment =>
                        assignment.ClientId == client.Id && assignment.UserId == member.Id && assignment.RevokedAt == null)))
                where routine.OfficeId == office.Id && client.OfficeId == office.Id
                    && routine.CompletedSteps < stepCount && routine.DueDate <= today
                    && (client.Status == ClientStatus.Active || client.Status == ClientStatus.Onboarding)
                    && ((eligibleAssignee && !db.InternalNotifications.Any(notification =>
                        notification.OfficeId == office.Id && notification.RecipientId == routine.AssigneeId
                        && notification.ReferenceId == routine.Id && notification.FiscalDueDate == routine.DueDate
                        && notification.Type == (routine.DueDate == today
                            ? InternalNotificationType.FiscalRoutineDueToday : InternalNotificationType.FiscalRoutineOverdue)))
                        || (!eligibleAssignee && escalateUnassigned && db.TeamMembers.Any(administrator =>
                            administrator.OfficeId == office.Id && administrator.IsActive && administrator.Role == TeamRole.Admin
                            && !db.InternalNotifications.Any(notification =>
                                notification.OfficeId == office.Id && notification.RecipientId == administrator.Id
                                && notification.ReferenceId == routine.Id && notification.FiscalDueDate == routine.DueDate
                                && notification.Type == (routine.DueDate == today
                                    ? InternalNotificationType.FiscalUnassignedDueToday : InternalNotificationType.FiscalUnassignedOverdue)))))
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
        if (routine.IsComplete || routine.DueDate is null)
            return false;
        var office = await offices.GetAsync(routine.OfficeId, ct);
        if (office is null)
            return false;
        var today = clock.Today(office.Timezone);
        if (routine.DueDate > today)
            return false;
        var client = await clients.GetAsync(routine.ClientId, ct);
        if (client is null || client.OfficeId != routine.OfficeId
            || client.Status is not ClientStatus.Active and not ClientStatus.Onboarding)
            return false;

        var assignee = routine.AssigneeId is { } assigneeId ? await members.GetAsync(assigneeId, ct) : null;
        InternalNotification[] notifications;
        if (assignee is not null && client.CanChange(assignee))
            notifications = [InternalNotification.CreateFiscalDeadlineAlert(routine, assignee.Id, today, clock.UtcNow)];
        else if (options.Value.EscalateUnassigned)
            notifications = (await members.ListByOfficeAsync(routine.OfficeId, ct))
                .Where(member => member.IsActive && member.Role == TeamRole.Admin)
                .OrderBy(member => member.Id)
                .Select(member => InternalNotification.CreateUnassignedFiscalDeadlineAlert(routine, member, today, clock.UtcNow))
                .ToArray();
        else
            return false;

        var written = 0;
        foreach (var notification in notifications)
            written += await InsertOnceAsync(notification, ct);
        await transaction.CommitAsync(ct);
        return written > 0;
    }

    private Task<int> InsertOnceAsync(InternalNotification notification, CancellationToken ct)
    {
        var type = notification.Type.ToString();
        return db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO internal_notifications
                ("Id", "OfficeId", "RecipientId", "ClientId", "Type", "ReferenceId", "CreatedAt", "FiscalPeriod", "FiscalDueDate")
            VALUES ({notification.Id}, {notification.OfficeId}, {notification.RecipientId}, {notification.ClientId},
                {type}, {notification.ReferenceId}, {notification.CreatedAt}, {notification.FiscalPeriod}, {notification.FiscalDueDate})
            ON CONFLICT ("OfficeId", "RecipientId", "ReferenceId", "Type", "FiscalDueDate")
                WHERE "FiscalDueDate" IS NOT NULL DO NOTHING
            """, ct);
    }
}
