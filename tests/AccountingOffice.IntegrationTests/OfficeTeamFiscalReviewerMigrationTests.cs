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
    public async Task Fiscal_reviewer_migration_preserves_existing_routines_on_reversal_and_reapplication()
    {
        await using var factory = new AccountingOfficeApiFactory();
        await TestDatabase.ResetAsync(factory.Services);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var now = DateTimeOffset.UtcNow;
        var office = new Office("Escritório fictício", null, "11.111.111/0001-11", "migration@example.com", now);
        var member = new TeamMember(office.Id, "reviewer@example.com", "Revisor fictício", TeamRole.Admin, now);
        var client = Client.Register(member, member, new ClientRegistrationData(EntityType.Company,
            "22.222.222/0001-22", "Cliente fictício", null, ServiceScope.Mixed, null, null,
            new DateOnly(2026, 11, 1)), new DateOnly(2026, 11, 1), now);
        var routine = new FiscalRoutine(office.Id, client.Id, new DateOnly(2026, 11, 1));
        routine.Plan(null, new DateOnly(2026, 12, 20));
        routine.Complete(FiscalRoutineStep.ReviewDocuments, false);
        routine.AssignReviewer(member.Id);
        db.Offices.Add(office);
        db.TeamMembers.Add(member);
        db.Clients.Add(client);
        db.Set<FiscalRoutine>().Add(routine);
        await db.SaveChangesAsync();
        var migrator = db.GetService<IMigrator>();
        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
        try
        {
            await migrator.MigrateAsync("AddFiscalUnassignedAlerts");
            Assert.Equal(1, await db.Database.SqlQuery<int>(
                $"""SELECT "CompletedSteps" AS "Value" FROM fiscal_routines WHERE "Id" = {routine.Id}""").SingleAsync());
            await migrator.MigrateAsync();
            Assert.Equal(applied, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
            var restored = await db.Set<FiscalRoutine>().AsNoTracking().SingleAsync(row => row.Id == routine.Id);
            Assert.Null(restored.ReviewerId);
            Assert.Equal(1, restored.CompletedSteps);
            Assert.Equal(new DateOnly(2026, 12, 20), restored.DueDate);
            Assert.Equal(client.Id, restored.ClientId);
            Assert.Equal(office.Id, restored.OfficeId);
            Assert.Equal(routine.GetChecklist(), restored.GetChecklist());
        }
        finally
        {
            await migrator.MigrateAsync();
        }
    }
}

