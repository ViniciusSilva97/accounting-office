using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Offices;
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
    public async Task Workflow_migration_preserves_legacy_progress_titles_and_frozen_order()
    {
        await using var factory = new AccountingOfficeApiFactory();
        await TestDatabase.ResetAsync(factory.Services);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var now = DateTimeOffset.UtcNow;
        var office = new Office("Escritório fictício", null, "11.111.111/0001-11", "migration@example.com", now);
        var actor = new TeamMember(office.Id, "workflow@example.com", "Autor fictício", TeamRole.Admin, now);
        var client = Client.Register(actor, actor, new ClientRegistrationData(EntityType.Company,
            "22.222.222/0001-22", "Cliente fictício", null, ServiceScope.Mixed, null, null,
            new DateOnly(2026, 11, 1)), new DateOnly(2026, 11, 1), now);
        db.Offices.Add(office);
        db.TeamMembers.Add(actor);
        db.Clients.Add(client);
        await db.SaveChangesAsync();
        var migrator = db.GetService<IMigrator>();
        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
        var index = Array.IndexOf(applied, "20261114000300_FreezeFiscalWorkflowV1");
        Assert.True(index > 0);
        var ids = new List<Guid>();
        try
        {
            await migrator.MigrateAsync(applied[index - 1]);
            foreach (var completed in new[] { 0, 1, 3 })
            {
                var id = Guid.NewGuid();
                ids.Add(id);
                var period = new DateOnly(2026, completed + 1, 1);
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO fiscal_routines
                        ("Id", "OfficeId", "ClientId", "Period", "CompletedSteps", "ReviewTitle", "PendingTitle", "ReleaseTitle")
                    VALUES ({id}, {office.Id}, {client.Id}, {period}, {completed},
                        'Conferência anterior', 'Pendências anteriores', 'Liberação anterior')
                    """);
            }
            await migrator.MigrateAsync();
            var restored = await db.Set<FiscalRoutine>().AsNoTracking().OrderBy(item => item.Period).ToArrayAsync();
            Assert.Equal(new[] { 0, 1, 3 }, restored.Select(item => item.CompletedSteps));
            Assert.Equal(ids, restored.Select(item => item.Id));
            Assert.All(restored, routine =>
            {
                Assert.Equal(1, routine.WorkflowVersion);
                Assert.Equal(3, routine.TotalSteps);
                Assert.Equal(new[] { FiscalRoutineStep.ReviewDocuments, FiscalRoutineStep.ResolvePendingItems,
                    FiscalRoutineStep.ReleaseForExternalProcessing }, routine.Steps);
                Assert.Equal("Conferência anterior", routine.ReviewTitle);
                Assert.Equal("Pendências anteriores", routine.PendingTitle);
                Assert.Equal("Liberação anterior", routine.ReleaseTitle);
            });
            Assert.False(restored[0].IsComplete);
            Assert.False(restored[1].IsComplete);
            Assert.True(restored[2].IsComplete);

            var tracked = await db.Set<FiscalRoutine>().SingleAsync(item => item.Id == ids[0]);
            db.Entry(tracked).Property<int[]>("_stepOrder").CurrentValue = [2, 1, 0];
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            db.ChangeTracker.Clear();
            tracked = await db.Set<FiscalRoutine>().SingleAsync(item => item.Id == ids[0]);
            db.Entry(tracked).Property(item => item.WorkflowVersion).CurrentValue = 2;
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            db.ChangeTracker.Clear();

            // Reversal removes only the new metadata; progress and the title snapshot survive.
            await migrator.MigrateAsync(applied[index - 1]);
            Assert.Equal(3, await db.Database.SqlQuery<int>(
                $"""SELECT "CompletedSteps" AS "Value" FROM fiscal_routines WHERE "Id" = {ids[2]}""").SingleAsync());
            await migrator.MigrateAsync();
            Assert.Equal(applied, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
            Assert.True((await db.Set<FiscalRoutine>().AsNoTracking().SingleAsync(item => item.Id == ids[2])).IsComplete);
        }
        finally
        {
            db.ChangeTracker.Clear();
            await migrator.MigrateAsync();
        }
    }
}
