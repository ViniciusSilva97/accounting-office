using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Reception_migration_preserves_bookings_previous_history_chat_and_fiscal_workflow()
    {
        await using var s = await OfficeScenario.CreateAsync(completedFiscal: true);
        var start = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(1).AddHours(13), TimeSpan.Zero);
        s.Factory.Clock.FixedNow = start.AddHours(-1);
        var chat = await AppointmentConversationAsync(s.Factory, s.ClientId, s.ContactId, "Migração da recepção");
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<AccountingOfficeDbContext>();
        var appointments = services.GetRequiredService<IAppointmentService>();
        var reception = services.GetRequiredService<IAppointmentReceptionService>();
        var old = Guid.NewGuid();
        var current = Guid.NewGuid();
        await appointments.RequestAsync(s.ClientId, s.ContactId, old, chat, start.AddDays(1), default);
        await appointments.RequestAsync(s.ClientId, s.ContactId, current, chat, start, default);
        await appointments.ConfirmAsync(s.MemberId, current, default);
        s.Factory.Clock.FixedNow = start;
        await reception.ArriveAsync(s.ClientId, s.ContactId, current, default);
        await reception.AdmitAsync(s.MemberId, current, default);
        s.Factory.Clock.FixedNow = start.AddMinutes(5);
        await reception.FinishAsync(s.MemberId, current, default);
        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
        var migrator = db.GetService<IMigrator>();
        try
        {
            await migrator.MigrateAsync("AddAppointmentRequests");
            Assert.Equal("Confirmed", await db.Database.SqlQuery<string>(
                $"""SELECT "Status" AS "Value" FROM appointments WHERE "Id" = {current}""").SingleAsync());
            Assert.Equal(2, await db.Database.SqlQuery<int>(
                $"""SELECT count(*)::int AS "Value" FROM appointment_activities WHERE "AppointmentId" = {current}""").SingleAsync());
            Assert.True(await db.SupportConversations.AnyAsync(row => row.Id == chat));
            await migrator.MigrateAsync();
            Assert.Equal(applied, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
            var restored = await db.Set<Appointment>().AsNoTracking().SingleAsync(row => row.Id == current);
            Assert.Equal(AppointmentStatus.Confirmed, restored.Status);
            Assert.Equal(s.MemberId, restored.AssigneeId);
            Assert.Equal(start, restored.StartsAt);
            Assert.Null(restored.ArrivedAt);
            Assert.Null(restored.AdmittedAt);
            Assert.Null(restored.FinishedAt);
            Assert.Equal(AppointmentStatus.Pending, (await db.Set<Appointment>().AsNoTracking().SingleAsync(row => row.Id == old)).Status);
            var events = await db.Set<AppointmentActivity>().AsNoTracking().Where(row => row.AppointmentId == current).ToArrayAsync();
            Assert.Equal(2, events.Length);
            Assert.Contains(events, row => row.Type == AppointmentActivityType.Requested);
            Assert.Contains(events, row => row.Type == AppointmentActivityType.Confirmed);
            var fiscal = await db.Set<FiscalRoutine>().AsNoTracking().SingleAsync(row => row.ClientId == s.ClientId
                && row.Period == new DateOnly(2026, 11, 1));
            Assert.True(fiscal.IsComplete);
            Assert.Equal(FiscalChecklist.Default, fiscal.GetChecklist());
        }
        finally { await migrator.MigrateAsync(); }
    }
}
