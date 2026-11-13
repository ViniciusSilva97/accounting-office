using AccountingOffice.Application.Notifications;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Notifications;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using AccountingOffice.Infrastructure.Routines;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    private static async Task VerifyUnassignedFiscalAlerts(AccountingOfficeApiFactory factory,
        HttpClient admin, HttpClient colleague, Guid clientId, Guid adminId, Guid memberId)
    {
        var options = factory.Services.GetRequiredService<IOptions<FiscalDeadlineAlertOptions>>().Value;
        Assert.False(options.EscalateUnassigned);
        var today = new DateOnly(2026, 11, 30);
        var now = new DateTimeOffset(2026, 12, 1, 1, 0, 0, TimeSpan.Zero);
        var extraAdminId = Guid.Empty;
        factory.Clock.FixedNow = now;
        try
        {
            Guid lateAdminId;
            Guid foreignAdminId;
            Guid[] routines;
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
                var actor = await db.TeamMembers.SingleAsync(member => member.Id == adminId);
                var client = await db.Clients.Include(row => row.Assignments).SingleAsync(row => row.Id == clientId);
                var otherId = await db.Clients.Where(row => row.LegalName == "Outra empresa fiscal").Select(row => row.Id).SingleAsync();
                var foreignOfficeId = await db.Offices.Where(office => office.Id != client.OfficeId).Select(office => office.Id).FirstAsync();
                var extraAdmin = new TeamMember(client.OfficeId, "escalation-admin@example.com", "Admin de escalonamento", TeamRole.Admin, now);
                var lateAdmin = new TeamMember(client.OfficeId, "later-admin@example.com", "Admin posterior", TeamRole.Admin, now);
                lateAdmin.ChangeAccess(actor, TeamRole.Admin, false, now);
                lateAdminId = lateAdmin.Id;
                var foreignAdmin = new TeamMember(foreignOfficeId, "foreign-escalation@example.com", "Admin externo", TeamRole.Admin, now);
                foreignAdminId = foreignAdmin.Id;
                var viewer = new TeamMember(client.OfficeId, "escalation-viewer@example.com", "Consulta", TeamRole.Viewer, now);
                var inactive = new TeamMember(client.OfficeId, "escalation-inactive@example.com", "Inativo", TeamRole.Analyst, now);
                db.ClientAssignments.Add(client.AssignMember(actor, viewer, now)!);
                db.ClientAssignments.Add(client.AssignMember(actor, inactive, now)!);
                inactive.ChangeAccess(actor, TeamRole.Analyst, false, now);
                db.TeamMembers.AddRange(extraAdmin, lateAdmin, foreignAdmin, viewer, inactive);
                var rows = new List<FiscalRoutine>();
                for (var month = 1; month <= 12; month++)
                {
                    var routine = new FiscalRoutine(client.OfficeId, month == 8 ? otherId : clientId, new DateOnly(2030, month, 1));
                    var assignee = month switch
                    {
                        6 => viewer.Id,
                        7 => inactive.Id,
                        8 => memberId,
                        9 => foreignAdminId,
                        _ => (Guid?)null,
                    };
                    var due = month switch
                    {
                        4 => today.AddDays(1),
                        5 => (DateOnly?)null,
                        10 => today.AddDays(-1),
                        _ => today,
                    };
                    routine.Plan(assignee, due);
                    if (month == 3)
                        foreach (var step in Enum.GetValues<FiscalRoutineStep>())
                            routine.Complete(step, false);
                    rows.Add(routine);
                }
                db.Set<FiscalRoutine>().AddRange(rows);
                await db.SaveChangesAsync();
                extraAdminId = extraAdmin.Id;
                routines = rows.Select(row => row.Id).ToArray();
            }
            Assert.False(await ProcessFiscalAlert(factory, routines[0]));
            options.EscalateUnassigned = true;
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var candidates = await scope.ServiceProvider.GetRequiredService<FiscalDeadlineAlertService>().ListCandidatesAsync(100, default);
                foreach (var month in new[] { 1, 2, 6, 7, 8, 9, 10, 11, 12 })
                    Assert.Contains(routines[month - 1], candidates);
                foreach (var month in new[] { 3, 4, 5 })
                    Assert.DoesNotContain(routines[month - 1], candidates);
                await scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>()
                    .PlanAsync(adminId, clientId, new DateOnly(2030, 2, 1), memberId, today, default);
            }
            Assert.True(await ProcessFiscalAlert(factory, routines[1]));
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var item = await scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>().InternalNotifications
                    .SingleAsync(notification => notification.ReferenceId == routines[1]);
                Assert.Equal(memberId, item.RecipientId);
                Assert.Equal(InternalNotificationType.FiscalRoutineDueToday, item.Type);
            }
            var concurrent = await Task.WhenAll(ProcessFiscalAlert(factory, routines[0]), ProcessFiscalAlert(factory, routines[0]));
            Assert.Single(concurrent, value => value);
            foreach (var month in new[] { 6, 7, 8, 9, 10 })
                Assert.True(await ProcessFiscalAlert(factory, routines[month - 1]));
            Guid firstAlert;
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
                foreach (var month in new[] { 1, 6, 7, 8, 9, 10 })
                {
                    var items = await db.InternalNotifications.Where(item => item.ReferenceId == routines[month - 1]).ToArrayAsync();
                    Assert.Equal(2, items.Length);
                    Assert.All(items, item => Assert.Contains(item.RecipientId, new[] { adminId, extraAdminId }));
                    Assert.DoesNotContain(items, item => item.RecipientId == foreignAdminId || item.RecipientId == lateAdminId);
                    Assert.All(items, item => Assert.Equal(month == 10
                        ? InternalNotificationType.FiscalUnassignedOverdue : InternalNotificationType.FiscalUnassignedDueToday, item.Type));
                }
                firstAlert = await db.InternalNotifications.Where(item => item.ReferenceId == routines[0] && item.RecipientId == adminId)
                    .Select(item => item.Id).SingleAsync();
                await scope.ServiceProvider.GetRequiredService<MarkInternalNotificationReadHandler>()
                    .HandleAsync(new(adminId, firstAlert), default);
            }
            Assert.False(await ProcessFiscalAlert(factory, routines[0]));
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
                var actor = await db.TeamMembers.SingleAsync(member => member.Id == adminId);
                var later = await db.TeamMembers.SingleAsync(member => member.Id == lateAdminId);
                later.ChangeAccess(actor, TeamRole.Admin, true, now);
                await db.SaveChangesAsync();
                Assert.Contains(routines[0], await scope.ServiceProvider.GetRequiredService<FiscalDeadlineAlertService>()
                    .ListCandidatesAsync(100, default));
            }
            Assert.True(await ProcessFiscalAlert(factory, routines[0]));
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
                Assert.Equal(3, await db.InternalNotifications.CountAsync(item => item.ReferenceId == routines[0]));
                Assert.NotNull((await db.InternalNotifications.SingleAsync(item => item.Id == firstAlert)).ReadAt);
                var actor = await db.TeamMembers.SingleAsync(member => member.Id == adminId);
                (await db.TeamMembers.SingleAsync(member => member.Id == lateAdminId)).ChangeAccess(actor, TeamRole.Admin, false, now);
                db.Entry(actor).Property(member => member.IsActive).CurrentValue = false;
                db.Entry(await db.TeamMembers.SingleAsync(member => member.Id == extraAdminId)).Property(member => member.IsActive).CurrentValue = false;
                await db.SaveChangesAsync();
            }
            Assert.False(await ProcessFiscalAlert(factory, routines[10]));
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
                Assert.DoesNotContain(routines[10], await scope.ServiceProvider.GetRequiredService<FiscalDeadlineAlertService>()
                    .ListCandidatesAsync(100, default));
                foreach (var id in new[] { adminId, extraAdminId })
                    db.Entry(await db.TeamMembers.SingleAsync(member => member.Id == id)).Property(member => member.IsActive).CurrentValue = true;
                await db.SaveChangesAsync();
            }
            factory.Clock.FixedNow = new DateTimeOffset(2026, 12, 1, 3, 0, 0, TimeSpan.Zero);
            Assert.True(await ProcessFiscalAlert(factory, routines[0]));
            Assert.False(await ProcessFiscalAlert(factory, routines[0]));
            var json = await admin.GetStringAsync("/api/v1/notifications");
            Assert.Contains("FiscalUnassignedDueToday", json);
            Assert.Contains("FiscalUnassignedOverdue", json);
            Assert.Contains($"/clients/{clientId}/fiscal-routine?competencia=2030-01", json);
            Assert.DoesNotContain("FiscalUnassigned", await colleague.GetStringAsync("/api/v1/notifications"));

            using (var worker = new FiscalDeadlineAlertWorker(factory.Services.GetRequiredService<IServiceScopeFactory>(),
                Options.Create(new FiscalDeadlineAlertOptions { Enabled = true, EscalateUnassigned = true, PollIntervalSeconds = 1 }),
                NullLogger<FiscalDeadlineAlertWorker>.Instance))
            {
                await worker.StartAsync(default);
                try
                {
                    var deadline = DateTimeOffset.UtcNow.AddSeconds(10);
                    while (!await HasAlert(factory, routines[11]) && DateTimeOffset.UtcNow < deadline)
                        await Task.Delay(50);
                    Assert.True(await HasAlert(factory, routines[11]));
                }
                finally
                {
                    await worker.StopAsync(default);
                }
            }
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
                var assignedCount = await db.InternalNotifications.CountAsync(item =>
                    item.Type == InternalNotificationType.FiscalRoutineDueToday || item.Type == InternalNotificationType.FiscalRoutineOverdue);
                var migrator = db.GetService<IMigrator>();
                // O formato dos IDs históricos exige o nome interpretado pelo gerador do ambiente.
                var target = db.GetService<IMigrationsIdGenerator>().GetName("202611120002_AddFiscalDeadlineAlerts");
                await migrator.MigrateAsync(target);
                Assert.False(await db.InternalNotifications.AnyAsync(item =>
                    item.Type == InternalNotificationType.FiscalUnassignedDueToday || item.Type == InternalNotificationType.FiscalUnassignedOverdue));
                Assert.Equal(assignedCount, await db.InternalNotifications.CountAsync(item =>
                    item.Type == InternalNotificationType.FiscalRoutineDueToday || item.Type == InternalNotificationType.FiscalRoutineOverdue));
                await migrator.MigrateAsync();
            }
        }
        finally
        {
            options.EscalateUnassigned = false;
            factory.Clock.FixedNow = null;
            if (extraAdminId != Guid.Empty)
            {
                await using var scope = factory.Services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
                db.Entry(await db.TeamMembers.SingleAsync(member => member.Id == adminId)).Property(member => member.IsActive).CurrentValue = true;
                db.Entry(await db.TeamMembers.SingleAsync(member => member.Id == extraAdminId)).Property(member => member.IsActive).CurrentValue = false;
                await db.SaveChangesAsync();
            }
        }
    }
}
