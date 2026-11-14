using AccountingOffice.Application.Routines;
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
    public async Task Revision_migration_preserves_routine_titles_progress_and_workflow_on_reapplication()
    {
        await using var s = await OfficeScenario.CreateAsync(completedFiscal: true);
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<AccountingOfficeDbContext>();
        await services.GetRequiredService<IFiscalChecklistSettings>().UpdateAsync(s.AdminId,
            new("Conferência preservada", "Pendência preservada", "Liberação preservada"), default);
        var routines = services.GetRequiredService<IFiscalRoutineService>();
        var period = new DateOnly(2044, 1, 1);
        await routines.StartAsync(s.AdminId, s.ClientId, period, default);
        await routines.CompleteAsync(s.AdminId, s.ClientId, period, FiscalRoutineStep.ReviewDocuments, default);
        var original = (await routines.GetAsync(s.AdminId, s.ClientId, period, default)).Routine!;
        Assert.NotNull(original.ChecklistRevisionId);
        var migrator = db.GetService<IMigrator>();
        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
        try
        {
            await migrator.MigrateAsync("FreezeFiscalWorkflowV1");
            Assert.Equal(1, await db.Database.SqlQuery<int>(
                $"""SELECT "CompletedSteps" AS "Value" FROM fiscal_routines WHERE "Id" = {original.Id}""").SingleAsync());
            Assert.Equal(original.ReviewTitle, await db.Database.SqlQuery<string>(
                $"""SELECT "ReviewTitle" AS "Value" FROM fiscal_routines WHERE "Id" = {original.Id}""").SingleAsync());
            await migrator.MigrateAsync();
            Assert.Equal(applied, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
            var restored = await db.Set<FiscalRoutine>().AsNoTracking().SingleAsync(row => row.Id == original.Id);
            Assert.Null(restored.ChecklistRevisionId);
            Assert.Equal(original.GetChecklist(), restored.GetChecklist());
            Assert.Equal(original.CompletedSteps, restored.CompletedSteps);
            Assert.Equal(original.WorkflowVersion, restored.WorkflowVersion);
            Assert.Equal(original.TotalSteps, restored.TotalSteps);
            Assert.Equal(original.Steps, restored.Steps);
            Assert.Empty(await db.Set<FiscalChecklistRevision>().AsNoTracking().ToArrayAsync());
            var legacy = await db.Set<FiscalRoutine>().AsNoTracking().SingleAsync(row => row.ClientId == s.ClientId
                && row.Period == new DateOnly(2026, 11, 1));
            Assert.True(legacy.IsComplete);
            Assert.Null(legacy.ChecklistRevisionId);
            Assert.Equal(FiscalChecklist.Default, legacy.GetChecklist());
        }
        finally { await migrator.MigrateAsync(); }
    }
}
