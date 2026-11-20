using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Common;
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
    public async Task Fiscal_recurrence_technical_failure_rolls_back_and_receipts_mode_and_scope_are_protected()
    {
        await using var s = await TemplateScenario(completedFiscal: true);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync("AddFiscalRoutineTemplateOrigin");
            Assert.Equal(3, await db.Database.SqlQuery<int>(
                $"""SELECT "CompletedSteps" AS "Value" FROM fiscal_routines WHERE "ClientId" = {s.ClientId} AND "Period" = DATE '2026-11-01'""").SingleAsync());
            await migrator.MigrateAsync();
        }
        var state = await ConfigureRecurrenceAsync(s, new(2054, 1, 1), s.MemberId);
        int auditCount;
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            auditCount = await db.AuditEvents.CountAsync();
            await db.Database.ExecuteSqlRawAsync("""
                CREATE FUNCTION fiscal_recurrence_probe() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'fictitious recurrence probe'; END $$;
                CREATE TRIGGER fiscal_recurrence_probe BEFORE INSERT ON fiscal_recurrence_runs
                    FOR EACH ROW EXECUTE FUNCTION fiscal_recurrence_probe();
                """);
        }
        var fault = await Assert.ThrowsAsync<DbUpdateException>(() => ExecuteRecurrenceAsync(s, state));
        Assert.Equal("P0001", Assert.IsType<PostgresException>(fault.InnerException).SqlState);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            Assert.False(await db.Set<FiscalRoutine>().AnyAsync(row => row.Period == state.Period));
            Assert.Empty(await db.Set<FiscalRecurrenceRun>().ToArrayAsync());
            Assert.Equal(auditCount, await db.AuditEvents.CountAsync());
            var rule = await db.Set<FiscalRecurrence>().SingleAsync();
            Assert.Equal(state.Recurrence!.Version, rule.Version);
            Assert.Equal(state.Period, rule.NextPeriod);
            await db.Database.ExecuteSqlRawAsync("""
                DROP TRIGGER fiscal_recurrence_probe ON fiscal_recurrence_runs;
                DROP FUNCTION fiscal_recurrence_probe();
                """);
        }
        var run = await ExecuteRecurrenceAsync(s, state);
        Assert.Equal(FiscalRecurrenceOutcome.Created, run.Outcome);
        Assert.Equal(run.Id, (await ExecuteRecurrenceAsync(s, state)).Id);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var db = services.GetRequiredService<AccountingOfficeDbContext>();
            var foreign = await db.TeamMembers.SingleAsync(row => row.Email == "foreign@example.com");
            db.Entry(foreign).Property(row => row.IsActive).CurrentValue = true;
            await db.SaveChangesAsync();
            var foreignClient = await db.Clients.Where(row => row.LegalName == "Cliente externo da fixture").Select(row => row.Id).SingleAsync();
            var service = services.GetRequiredService<IFiscalRecurrenceService>();
            var preview = await service.ReadAsync(foreign.Id, foreignClient, state.Period, null, 1, default);
            await service.SaveAsync(foreign.Id, foreignClient, new(0, state.Period, foreign.Id, null, true, null), preview.Model.Selection, default);
            var foreignRule = await db.Set<FiscalRecurrence>().SingleAsync(row => row.ClientId == foreignClient);
            var wrongRule = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"""UPDATE fiscal_recurrence_runs SET "RecurrenceId" = {foreignRule.Id} WHERE "Id" = {run.Id}"""));
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, wrongRule.SqlState);
            await services.GetRequiredService<IFiscalRoutineService>().StartAsync(foreign.Id, foreignClient, state.Period, default);
            var foreignRoutine = await db.Set<FiscalRoutine>().SingleAsync(row => row.ClientId == foreignClient && row.Period == state.Period);
            var wrongRoutine = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"""UPDATE fiscal_recurrence_runs SET "RoutineId" = {foreignRoutine.Id} WHERE "Id" = {run.Id}"""));
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, wrongRoutine.SqlState);
            var wrongMode = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"""UPDATE fiscal_recurrences SET "Mode" = 'Automatic' WHERE "Id" = {state.Recurrence!.Id}"""));
            Assert.Equal(PostgresErrorCodes.CheckViolation, wrongMode.SqlState);
            var migrator = db.GetService<IMigrator>();
            var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
            try
            {
                var refusal = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync("AddFiscalRoutineTemplateOrigin"));
                Assert.Equal("P0001", refusal.SqlState);
                Assert.Contains("Preserve a configuração", refusal.MessageText);
                Assert.Equal(run.Id, (await db.Set<FiscalRecurrenceRun>().AsNoTracking().SingleAsync()).Id);
            }
            finally { await migrator.MigrateAsync(); }
            Assert.Equal(applied, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
        }
        foreach (var kind in new[] { "receipt-update", "receipt-delete", "rule-delete", "mode" })
        foreach (var synchronous in new[] { false, true })
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            if (kind.StartsWith("receipt", StringComparison.Ordinal))
            {
                var receipt = await db.Set<FiscalRecurrenceRun>().SingleAsync(row => row.Id == run.Id);
                if (kind == "receipt-delete") db.Remove(receipt);
                else db.Entry(receipt).Property(row => row.Outcome).CurrentValue = FiscalRecurrenceOutcome.Blocked;
            }
            else
            {
                var rule = await db.Set<FiscalRecurrence>().SingleAsync(row => row.Id == state.Recurrence!.Id);
                if (kind == "rule-delete") db.Remove(rule);
                else db.Entry(rule).Property(row => row.Mode).CurrentValue = "Automatic";
            }
            if (synchronous) Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
            else await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task Fiscal_recurrence_history_is_paginated_and_new_configuration_month_respects_office_timezone()
    {
        await using var s = await TemplateScenario();
        s.Factory.Clock.FixedNow = new DateTimeOffset(2026, 12, 1, 1, 0, 0, TimeSpan.Zero);
        Assert.Equal(new DateOnly(2026, 11, 1), (await ReadRecurrenceAsync(s)).Period);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var office = await db.Offices.SingleAsync(row => row.Email == "office@example.com");
            db.Entry(office).Property(row => row.Timezone).CurrentValue = "Pacific/Kiritimati";
            await db.SaveChangesAsync();
        }
        Assert.Equal(new DateOnly(2026, 12, 1), (await ReadRecurrenceAsync(s)).Period);
        var state = await ConfigureRecurrenceAsync(s, new(2055, 1, 1), s.AdminId);
        for (var i = 0; i < 21; i++)
        {
            await ExecuteRecurrenceAsync(s, state);
            state = await ReadRecurrenceAsync(s);
        }
        Assert.True(state.HasNext);
        Assert.Equal(20, state.Runs.Count);
        Assert.Equal(21, state.Runs[0].ControlVersion);
        var last = await ReadRecurrenceAsync(s, page: 2);
        Assert.False(last.HasNext);
        Assert.Equal(1, Assert.Single(last.Runs).ControlVersion);
        Assert.Equal("Pacific/Kiritimati", state.TimeZone.Id);
        Assert.Equal(new DateOnly(2056, 10, 1), state.Recurrence!.NextPeriod);
        await Assert.ThrowsAsync<DomainValidationException>(() => ReadRecurrenceAsync(s, page: 0));
        await Assert.ThrowsAsync<DomainValidationException>(() => ReadRecurrenceAsync(s, page: 10001));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var family = Guid.NewGuid();
            await services.GetRequiredService<IFiscalTemplateCatalog>().PublishAsync(s.AdminId,
                SelectionDraft(family, 0, new(2055, 1, 1), "Outra família"), default);
            var custom = await ReadRecurrenceAsync(s, choice: new(family));
            Assert.False(custom.MatchesConfiguration);
            var html = await s.Admin.GetStringAsync($"/clients/{s.ClientId}/fiscal-recurrence?modelo={family}");
            Assert.DoesNotContain("Confirmar competência e registrar recibo", System.Net.WebUtility.HtmlDecode(html));
            var db = services.GetRequiredService<AccountingOfficeDbContext>();
            var admin = await db.TeamMembers.SingleAsync(row => row.Id == s.AdminId);
            db.Entry(admin).Property(row => row.IsActive).CurrentValue = false;
            await db.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => ReadRecurrenceAsync(s));
    }
}
