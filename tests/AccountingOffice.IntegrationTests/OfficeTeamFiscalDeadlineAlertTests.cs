using System.Net;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Notifications;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using AccountingOffice.Infrastructure.Routines;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    private static async Task VerifyFiscalDeadlineAlerts(AccountingOfficeApiFactory factory,
        HttpClient admin, HttpClient colleague, Guid clientId, Guid adminId, Guid memberId)
    {
        var today = new DateOnly(2026, 11, 30);
        factory.Clock.FixedNow = new DateTimeOffset(2026, 12, 1, 1, 0, 0, TimeSpan.Zero);
        try
        {
            Guid dueToday;
            Guid completed;
            Guid noDate;
            Guid future;
            Guid noAccess;
            Guid inactive;
            Guid unassigned;
            Guid workerTarget;
            Guid foreign;
            ClientStatus originalStatus;
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                Assert.False(scope.ServiceProvider.GetRequiredService<IOptions<FiscalDeadlineAlertOptions>>().Value.Enabled);
                var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
                var client = await db.Clients.SingleAsync(row => row.Id == clientId);
                originalStatus = client.Status;
                var otherId = await db.Clients.Where(row => row.LegalName == "Outra empresa fiscal").Select(row => row.Id).SingleAsync();
                var foreignId = await db.TeamMembers.Where(row => row.Email == "foreign@example.com").Select(row => row.Id).SingleAsync();
                FiscalRoutine Add(int month, Guid owner, Guid? assignee, DateOnly? deadline)
                {
                    var routine = new FiscalRoutine(client.OfficeId, owner, new DateOnly(2029, month, 1));
                    routine.Plan(assignee, deadline);
                    db.Set<FiscalRoutine>().Add(routine);
                    return routine;
                }
                dueToday = Add(1, clientId, memberId, today).Id;
                var done = Add(2, clientId, memberId, today.AddDays(-1));
                foreach (var step in Enum.GetValues<FiscalRoutineStep>()) done.Complete(step, false);
                completed = done.Id;
                noDate = Add(3, clientId, memberId, null).Id;
                future = Add(4, clientId, memberId, today.AddDays(1)).Id;
                noAccess = Add(5, otherId, memberId, new DateOnly(1999, 1, 1)).Id;
                inactive = Add(6, clientId, memberId, today).Id;
                unassigned = Add(7, clientId, null, today).Id;
                workerTarget = Add(8, clientId, memberId, today).Id;
                foreign = Add(9, clientId, foreignId, new DateOnly(1999, 1, 1)).Id;
                await db.SaveChangesAsync();
            }
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var service = scope.ServiceProvider.GetRequiredService<FiscalDeadlineAlertService>();
                var candidates = await service.ListCandidatesAsync(100, default);
                Assert.Contains(dueToday, candidates);
                Assert.Contains(workerTarget, candidates);
                foreach (var id in new[] { completed, noDate, future, noAccess, unassigned, foreign })
                    Assert.DoesNotContain(id, candidates);
                Assert.True((await service.ListCandidatesAsync(1, default)).Count <= 1);
            }

            using (var disabled = new FiscalDeadlineAlertWorker(
                factory.Services.GetRequiredService<IServiceScopeFactory>(),
                Options.Create(new FiscalDeadlineAlertOptions()), NullLogger<FiscalDeadlineAlertWorker>.Instance))
            {
                await disabled.StartAsync(default);
                await disabled.StopAsync(default);
            }
            Assert.False(await HasAlert(factory, workerTarget));
            var results = await Task.WhenAll(ProcessFiscalAlert(factory, dueToday), ProcessFiscalAlert(factory, dueToday));
            Assert.Single(results, emitted => emitted);
            Assert.Single(results, emitted => !emitted);
            Assert.False(await ProcessFiscalAlert(factory, dueToday));
            Guid notificationId;
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
                var notification = await db.InternalNotifications.SingleAsync(item => item.ReferenceId == dueToday);
                notificationId = notification.Id;
                Assert.Equal(InternalNotificationType.FiscalRoutineDueToday, notification.Type);
                Assert.Equal(new DateOnly(2029, 1, 1), notification.FiscalPeriod);
                Assert.Equal(today, notification.FiscalDueDate);
                Assert.Equal(memberId, notification.RecipientId);
                var member = await db.TeamMembers.SingleAsync(item => item.Id == memberId);
                db.Entry(member).Property(item => item.IsActive).CurrentValue = false;
                await db.SaveChangesAsync();
            }
            Assert.False(await ProcessFiscalAlert(factory, inactive));
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
                var member = await db.TeamMembers.SingleAsync(item => item.Id == memberId);
                db.Entry(member).Property(item => item.IsActive).CurrentValue = true;
                db.Entry(member).Property(item => item.Role).CurrentValue = TeamRole.Viewer;
                await db.SaveChangesAsync();
            }
            Assert.False(await ProcessFiscalAlert(factory, inactive));
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
                var member = await db.TeamMembers.SingleAsync(item => item.Id == memberId);
                db.Entry(member).Property(item => item.Role).CurrentValue = TeamRole.Analyst;
                var client = await db.Clients.SingleAsync(item => item.Id == clientId);
                db.Entry(client).Property(item => item.Status).CurrentValue = ClientStatus.Suspended;
                await db.SaveChangesAsync();
            }
            Assert.False(await ProcessFiscalAlert(factory, workerTarget));
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
                var client = await db.Clients.SingleAsync(item => item.Id == clientId);
                db.Entry(client).Property(item => item.Status).CurrentValue = originalStatus;
                await db.SaveChangesAsync();
                var service = scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>();
                await service.PlanAsync(adminId, clientId, new DateOnly(2029, 6, 1), memberId, null, default);
            }
            Assert.False(await ProcessFiscalAlert(factory, inactive));
            foreach (var id in new[] { completed, noDate, future, unassigned })
                Assert.False(await ProcessFiscalAlert(factory, id));
            Assert.False(await ProcessFiscalAlert(factory, noAccess));
            Assert.False(await ProcessFiscalAlert(factory, foreign));
            Assert.False(await ProcessFiscalAlert(factory, Guid.NewGuid()));

            var notifications = await colleague.GetStringAsync("/api/v1/notifications");
            Assert.Contains($"/clients/{clientId}/fiscal-routine?competencia=2029-01", notifications);
            Assert.Contains("FiscalRoutineDueToday", notifications);
            var page = await colleague.GetStringAsync("/dashboard");
            Assert.Contains("Prioridades de hoje", page);
            Assert.Contains("datetime=\"2026-11-30\"", page);
            var overdueLink = $"/clients/{clientId}/fiscal-routine?competencia=2029-09";
            var todayLink = $"/clients/{clientId}/fiscal-routine?competencia=2029-01";
            Assert.Contains(overdueLink, page);
            Assert.Contains(todayLink, page);
            Assert.True(page.IndexOf(overdueLink, StringComparison.Ordinal)
                < page.IndexOf(todayLink, StringComparison.Ordinal));
            Assert.DoesNotContain("competencia=2029-05", page);
            Assert.Equal(HttpStatusCode.Redirect, (await colleague.PostAsync("/dashboard?handler=Read",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(page),
                    ["notificationId"] = notificationId.ToString(),
                }))).StatusCode);
            Assert.False(await ProcessFiscalAlert(factory, dueToday));
            await using (var scope = factory.Services.CreateAsyncScope())
                Assert.DoesNotContain(dueToday, await scope.ServiceProvider.GetRequiredService<FiscalDeadlineAlertService>()
                    .ListCandidatesAsync(100, default));

            factory.Clock.FixedNow = new DateTimeOffset(2026, 12, 1, 3, 0, 0, TimeSpan.Zero);
            Assert.True(await ProcessFiscalAlert(factory, dueToday));
            Assert.False(await ProcessFiscalAlert(factory, dueToday));
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var service = scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>();
                await service.PlanAsync(adminId, clientId, new DateOnly(2029, 1, 1), memberId, today.AddDays(1), default);
            }
            Assert.True(await ProcessFiscalAlert(factory, dueToday));
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var service = scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>();
                await service.PlanAsync(adminId, clientId, new DateOnly(2029, 1, 1), adminId, today.AddDays(1), default);
            }
            Assert.True(await ProcessFiscalAlert(factory, dueToday));
            Assert.False(await ProcessFiscalAlert(factory, dueToday));
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
                var alerts = await db.InternalNotifications.Where(item => item.ReferenceId == dueToday).ToArrayAsync();
                Assert.Equal(4, alerts.Length);
                Assert.Contains(alerts, item => item.Type == InternalNotificationType.FiscalRoutineOverdue && item.FiscalDueDate == today);
                Assert.Contains(alerts, item => item.RecipientId == adminId && item.FiscalDueDate == today.AddDays(1));
                Assert.True(await db.InternalNotifications.AnyAsync(item => item.FiscalDueDate == null && item.FiscalPeriod == null));
                var service = scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>();
                foreach (var step in Enum.GetValues<FiscalRoutineStep>())
                    await service.CompleteAsync(adminId, clientId, new DateOnly(2029, 1, 1), step, default);
            }
            Assert.False(await ProcessFiscalAlert(factory, dueToday));

            Assert.Contains($"/clients/{clientId}/fiscal-routine?competencia=2029-01",
                await admin.GetStringAsync("/api/v1/notifications"));
            using var worker = new FiscalDeadlineAlertWorker(factory.Services.GetRequiredService<IServiceScopeFactory>(),
                Options.Create(new FiscalDeadlineAlertOptions { Enabled = true, PollIntervalSeconds = 1 }),
                NullLogger<FiscalDeadlineAlertWorker>.Instance);
            await worker.StartAsync(default);
            try
            {
                var deadline = DateTimeOffset.UtcNow.AddSeconds(10);
                while (!await HasAlert(factory, workerTarget) && DateTimeOffset.UtcNow < deadline)
                    await Task.Delay(50);
                Assert.True(await HasAlert(factory, workerTarget));
            }
            finally
            {
                await worker.StopAsync(default);
            }
        }
        finally
        {
            factory.Clock.FixedNow = null;
        }
    }

    private static async Task<bool> ProcessFiscalAlert(AccountingOfficeApiFactory factory, Guid routineId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<FiscalDeadlineAlertService>().ProcessAsync(routineId, default);
    }

    private static async Task<bool> HasAlert(AccountingOfficeApiFactory factory, Guid routineId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>().InternalNotifications
            .AnyAsync(item => item.ReferenceId == routineId);
    }
}
