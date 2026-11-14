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
    public async Task Appointment_migration_reverses_and_reapplies_without_changing_conversations_or_fiscal_routines()
    {
        await using var s = await OfficeScenario.CreateAsync(completedFiscal: true);
        var chat = await AppointmentConversationAsync(s.Factory, s.ClientId, s.ContactId, "Migração de agenda");
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<AccountingOfficeDbContext>();
        var id = Guid.NewGuid();
        var appointments = services.GetRequiredService<IAppointmentService>();
        await appointments.RequestAsync(s.ClientId, s.ContactId, id, chat, DateTimeOffset.UtcNow.AddDays(3), default);
        await appointments.ConfirmAsync(s.AdminId, id, default);
        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
        var migrator = db.GetService<IMigrator>();
        try
        {
            await migrator.MigrateAsync("AddFiscalChecklistRevisions");
            Assert.True(await db.SupportConversations.AsNoTracking().AnyAsync(row => row.Id == chat));
            Assert.Single(await db.SupportConversationEntries.AsNoTracking().Where(row => row.ConversationId == chat).ToArrayAsync());
            await migrator.MigrateAsync();
            Assert.Equal(applied, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
            Assert.Empty(await db.Set<Appointment>().AsNoTracking().ToArrayAsync());
            var routine = await db.Set<FiscalRoutine>().AsNoTracking().SingleAsync(row => row.ClientId == s.ClientId
                && row.Period == new DateOnly(2026, 11, 1));
            Assert.True(routine.IsComplete);
            Assert.Equal(1, routine.WorkflowVersion);
            Assert.Equal(3, routine.TotalSteps);
            Assert.Equal(FiscalChecklist.Default, routine.GetChecklist());
        }
        finally { await migrator.MigrateAsync(); }
    }
}
