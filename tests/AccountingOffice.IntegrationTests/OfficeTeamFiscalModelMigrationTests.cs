using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Fiscal_model_origin_migration_preserves_legacy_data_and_enforces_office_and_single_source_in_database()
    {
        await using var s = await TemplateScenario(completedFiscal: true);
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<AccountingOfficeDbContext>();
        var migrator = db.GetService<IMigrator>();
        var old = await db.Set<FiscalRoutine>().AsNoTracking().SingleAsync(row => row.ClientId == s.ClientId
            && row.Period == new DateOnly(2026, 11, 1));
        await migrator.MigrateAsync("AddFiscalTemplateCatalog");
        Assert.Equal(old.CompletedSteps, await db.Database.SqlQuery<int>(
            $"""SELECT "CompletedSteps" AS "Value" FROM fiscal_routines WHERE "Id" = {old.Id}""").SingleAsync());
        await migrator.MigrateAsync();
        var restored = await db.Set<FiscalRoutine>().AsNoTracking().SingleAsync(row => row.Id == old.Id);
        Assert.Null(restored.TemplateRevisionId);
        Assert.Equal(old.ChecklistRevisionId, restored.ChecklistRevisionId);
        Assert.Equal(old.GetChecklist(), restored.GetChecklist());
        Assert.Equal(old.CompletedSteps, restored.CompletedSteps);
        Assert.Equal(old.Steps, restored.Steps);
        var catalog = services.GetRequiredService<IFiscalTemplateCatalog>();
        var family = Guid.NewGuid();
        var own = await catalog.PublishAsync(s.AdminId, SelectionDraft(family, 0, new(2049, 1, 1), "Origem"), default);
        var foreign = await db.TeamMembers.SingleAsync(row => row.Email == "foreign@example.com");
        db.Entry(foreign).Property(row => row.IsActive).CurrentValue = true;
        await db.SaveChangesAsync();
        var external = await catalog.PublishAsync(foreign.Id, SelectionDraft(Guid.NewGuid(), 0, new(2049, 1, 1), "Outro"), default);
        var foreignKey = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE fiscal_routines SET "TemplateRevisionId" = {external} WHERE "Id" = {old.Id}"""));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, foreignKey.SqlState);
        var routines = services.GetRequiredService<IFiscalRoutineService>();
        await routines.StartAsync(s.AdminId, s.ClientId, new(2049, 1, 1), new(own, null), default);
        var created = (await routines.GetAsync(s.AdminId, s.ClientId, new(2049, 1, 1), default)).Routine!;
        await services.GetRequiredService<IFiscalChecklistSettings>().UpdateAsync(s.AdminId,
            new("Padrão", "Pendências", "Liberação"), default);
        var standard = (await routines.PreviewStartAsync(s.AdminId, s.ClientId, new(2049, 2, 1), null, null, default))
            .Selection.ChecklistRevisionId!.Value;
        var check = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE fiscal_routines SET "ChecklistRevisionId" = {standard} WHERE "Id" = {created.Id}"""));
        Assert.Equal(PostgresErrorCodes.CheckViolation, check.SqlState);
        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
        try
        {
            var refusal = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync("AddFiscalTemplateCatalog"));
            Assert.Equal("P0001", refusal.SqlState);
            Assert.Contains("Preserve a origem", refusal.MessageText);
            Assert.Contains("20261118000400_AddFiscalRoutineTemplateOrigin", await db.Database.GetAppliedMigrationsAsync());
            var after = await db.Set<FiscalRoutine>().AsNoTracking().SingleAsync(row => row.Id == created.Id);
            Assert.Equal(own, after.TemplateRevisionId);
            Assert.Equal(created.GetChecklist(), after.GetChecklist());
        }
        finally { await migrator.MigrateAsync(); }
        Assert.Equal(applied, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
    }
}
