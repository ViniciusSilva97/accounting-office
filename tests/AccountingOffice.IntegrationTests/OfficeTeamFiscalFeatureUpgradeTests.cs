using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Existing_main_with_workflow_snapshot_can_apply_earlier_reviewer_and_evidence_migrations()
    {
        await using var s = await OfficeScenario.CreateAsync(completedFiscal: true);
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var period = new DateOnly(2026, 11, 1);
        var original = await db.Set<FiscalRoutine>().AsNoTracking()
            .SingleAsync(row => row.ClientId == s.ClientId && row.Period == period);
        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
        try
        {
            // Reproduce the released main schema: snapshot migration is already applied,
            // while these two older identifiers have not been installed yet.
            await db.Database.ExecuteSqlRawAsync("""
                DROP TABLE fiscal_routine_evidence;
                ALTER TABLE fiscal_routines DROP COLUMN "ReviewerId";
                DELETE FROM "__EFMigrationsHistory" WHERE "MigrationId" IN
                    ('20261114000100_AddFiscalRoutineReviewer', '20261114000200_AddFiscalRoutineEvidence');
                """);
            Assert.Contains("20261114000300_FreezeFiscalWorkflowV1", await db.Database.GetAppliedMigrationsAsync());
            Assert.Equal(new[] { "20261114000100_AddFiscalRoutineReviewer", "20261114000200_AddFiscalRoutineEvidence" },
                (await db.Database.GetPendingMigrationsAsync()).ToArray());
            await db.Database.MigrateAsync();
            Assert.Equal(applied, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
            var restored = await db.Set<FiscalRoutine>().AsNoTracking().SingleAsync(row => row.Id == original.Id);
            Assert.True(restored.IsComplete);
            Assert.Equal(original.CompletedSteps, restored.CompletedSteps);
            Assert.Equal(original.WorkflowVersion, restored.WorkflowVersion);
            Assert.Equal(original.TotalSteps, restored.TotalSteps);
            Assert.Equal(original.Steps, restored.Steps);
            Assert.Equal(original.GetChecklist(), restored.GetChecklist());
            Assert.Equal(original.AssigneeId, restored.AssigneeId);
            Assert.Equal(original.DueDate, restored.DueDate);
            Assert.Null(restored.ReviewerId);
            Assert.Empty(await db.Set<FiscalRoutineEvidence>().AsNoTracking().ToArrayAsync());
        }
        finally { await db.Database.MigrateAsync(); }
    }
}
