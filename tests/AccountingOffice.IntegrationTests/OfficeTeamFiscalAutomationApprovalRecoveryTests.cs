using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Identity;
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
    public async Task Automation_decisions_are_atomic_immutable_scoped_and_migration_preserves_assisted_history()
    {
        await using var s = await TemplateScenario(completedFiscal: true);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync("AddFiscalRecurrences");
            Assert.Equal(3, await db.Database.SqlQuery<int>(
                $"""SELECT "CompletedSteps" AS "Value" FROM fiscal_routines WHERE "ClientId" = {s.ClientId} AND "Period" = DATE '2026-11-01'""").SingleAsync());
            await migrator.MigrateAsync();
        }
        await ConfigureRecurrenceAsync(s, new(2061, 1, 1), s.MemberId);
        var state = await ReadApprovalAsync(s);
        int auditCount;
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            auditCount = await db.AuditEvents.CountAsync();
            await db.Database.ExecuteSqlRawAsync("""
                CREATE FUNCTION automation_approval_probe() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'fictitious approval probe'; END $$;
                CREATE TRIGGER automation_approval_probe BEFORE INSERT ON fiscal_automation_approvals
                    FOR EACH ROW EXECUTE FUNCTION automation_approval_probe();
                """);
        }
        await Assert.ThrowsAsync<DbUpdateException>(() => ApproveAutomationAsync(s, state));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            Assert.Empty(await db.Set<FiscalAutomationApproval>().ToArrayAsync());
            Assert.Equal(auditCount, await db.AuditEvents.CountAsync());
            Assert.Equal(state.Configuration.Recurrence!.Version, (await db.Set<FiscalRecurrence>().SingleAsync()).Version);
            await db.Database.ExecuteSqlRawAsync("""
                DROP TRIGGER automation_approval_probe ON fiscal_automation_approvals;
                DROP FUNCTION automation_approval_probe();
                """);
        }
        await ApproveAutomationAsync(s, state);
        var approval = Assert.Single((await ReadApprovalAsync(s)).History);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var foreign = await db.TeamMembers.SingleAsync(row => row.Email == "foreign@example.com");
            var badActor = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"""UPDATE fiscal_automation_approvals SET "ActorId" = {foreign.Id} WHERE "Id" = {approval.Id}"""));
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, badActor.SqlState);
            var badResponsible = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"""UPDATE fiscal_automation_approvals SET "ResponsibleId" = {foreign.Id} WHERE "Id" = {approval.Id}"""));
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, badResponsible.SqlState);
            var invalidPolicy = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"""UPDATE fiscal_automation_approvals SET "Policy" = 'execute-now' WHERE "Id" = {approval.Id}"""));
            Assert.Equal(PostgresErrorCodes.CheckViolation, invalidPolicy.SqlState);
            var migrator = db.GetService<IMigrator>();
            var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
            var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync("AddFiscalRecurrences"));
            Assert.Contains("Preserve as decisões", refused.MessageText);
            await migrator.MigrateAsync();
            Assert.Equal(applied, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
            Assert.True((await db.Set<FiscalRoutine>().SingleAsync(row => row.ClientId == s.ClientId
                && row.Period == new DateOnly(2026, 11, 1))).IsComplete);
        }
        foreach (var delete in new[] { false, true })
        foreach (var synchronous in new[] { false, true })
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var row = await db.Set<FiscalAutomationApproval>().SingleAsync();
            if (delete) db.Remove(row);
            else db.Entry(row).Property(item => item.Reason).CurrentValue = "Reescrita proibida";
            if (synchronous) Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
            else await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var original = await db.TeamMembers.SingleAsync(row => row.Id == s.AdminId);
            var another = new TeamMember(original.OfficeId, "approver@example.com", "Outro administrador", TeamRole.Admin, s.Factory.Clock.UtcNow);
            db.Add(another);
            db.Entry(original).Property(row => row.Role).CurrentValue = TeamRole.Accountant;
            await db.SaveChangesAsync();
            var current = await scope.ServiceProvider.GetRequiredService<IFiscalAutomationApprovalService>()
                .ReadAsync(another.Id, s.ClientId, 1, default);
            Assert.False(current.MatchesCurrentConfiguration);
            Assert.Contains("aprovador perdeu", current.ReviewMessage);
            Assert.Equal(approval.ActorId, Assert.Single(current.History).ActorId);
        }
    }
}
