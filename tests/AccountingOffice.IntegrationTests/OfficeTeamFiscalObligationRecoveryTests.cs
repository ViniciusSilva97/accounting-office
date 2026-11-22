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
    public async Task Fiscal_obligation_atomic_audit_migration_scope_and_history_protections_preserve_old_routines()
    {
        await using var s = await TemplateScenario(completedFiscal: true);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var migrator = db.GetService<IMigrator>(); await migrator.MigrateAsync("AddFiscalAutomation");
            Assert.True((await db.Set<FiscalRoutine>().SingleAsync(x => x.ClientId == s.ClientId && x.Period == new DateOnly(2026, 11, 1))).IsComplete);
            await migrator.MigrateAsync();
            await db.Database.ExecuteSqlRawAsync("""
                CREATE FUNCTION obligation_audit_probe() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN IF NEW."ObjectType" = 'FiscalObligation' THEN RAISE EXCEPTION 'fictitious audit failure'; END IF; RETURN NEW; END $$;
                CREATE TRIGGER obligation_audit_probe BEFORE INSERT ON audit_events FOR EACH ROW EXECUTE FUNCTION obligation_audit_probe();
                """);
        }
        var draft = ObligationDraft();
        await Assert.ThrowsAsync<DbUpdateException>(() => SaveObligation(s, draft));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            Assert.Empty(await db.Set<FiscalObligation>().ToArrayAsync());
            Assert.False(await db.AuditEvents.AnyAsync(x => x.ObjectType == nameof(FiscalObligation)));
            await db.Database.ExecuteSqlRawAsync("DROP TRIGGER obligation_audit_probe ON audit_events; DROP FUNCTION obligation_audit_probe();");
        }
        await SaveObligation(s, draft);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var foreign = await db.TeamMembers.SingleAsync(x => x.Email == "foreign@example.com");
            var wrong = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"""UPDATE fiscal_obligations SET "AssigneeId" = {foreign.Id} WHERE "Id" = {draft.Id}"""));
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, wrong.SqlState);
            var invalid = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"""UPDATE fiscal_obligations SET "Status" = 'Transmitted' WHERE "Id" = {draft.Id}"""));
            Assert.Equal(PostgresErrorCodes.CheckViolation, invalid.SqlState);
            var migrator = db.GetService<IMigrator>();
            var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
            var refusal = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync("AddFiscalAutomation"));
            Assert.Contains("Preserve as obrigações", refusal.MessageText);
            await migrator.MigrateAsync(); Assert.Equal(applied, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
        }
        foreach (var field in new[] { "delete", "Period", "CreatedAt", "CreatedById", "audit" })
        foreach (var sync in new[] { false, true })
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var item = await db.Set<FiscalObligation>().SingleAsync();
            if (field == "delete") db.Remove(item);
            else if (field == "Period") db.Entry(item).Property(x => x.Period).CurrentValue = item.Period.AddMonths(1);
            else if (field == "CreatedAt") db.Entry(item).Property(x => x.CreatedAt).CurrentValue = item.CreatedAt.AddMinutes(1);
            else if (field == "CreatedById") db.Entry(item).Property(x => x.CreatedById).CurrentValue = s.MemberId;
            else db.Entry(await db.AuditEvents.SingleAsync(x => x.ObjectId == draft.Id)).Property(x => x.MetadataJson).CurrentValue = "{}";
            if (sync) Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
            else await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
    }
    [Fact]
    public async Task Fiscal_obligation_foreign_scope_invalid_assignee_and_inactive_client_cannot_mutate()
    {
        await using var s = await TemplateScenario();
        var draft = ObligationDraft(); await SaveObligation(s, draft);
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IFiscalObligationService>();
        var foreign = await db.TeamMembers.SingleAsync(x => x.Email == "foreign@example.com");
        db.Entry(foreign).Property(x => x.IsActive).CurrentValue = true; await db.SaveChangesAsync();
        var foreignClient = await db.Clients.Where(x => x.LegalName == "Cliente externo da fixture").Select(x => x.Id).SingleAsync();
        var other = ObligationDraft(); await service.SaveAsync(foreign.Id, foreignClient, other, default);
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => service.CalendarAsync(s.AdminId, draft.Period, foreignClient, false, FiscalResponsibility.All, 1, default));
        await Assert.ThrowsAsync<DomainNotFoundException>(() => service.ReadAsync(s.AdminId, s.ClientId, other.Id, default));
        await Assert.ThrowsAsync<DomainConflictException>(() => service.SaveAsync(s.AdminId, s.ClientId, other, default));
        await Assert.ThrowsAsync<DomainValidationException>(() => service.SaveAsync(s.AdminId, s.ClientId,
            ObligationDraft() with { AssigneeId = foreign.Id }, default));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => service.TransitionAsync(s.ContactId, s.ClientId, draft.Id, 1, FiscalObligationStatus.Completed, "Motivo", default));
        await Assert.ThrowsAsync<DomainValidationException>(() => service.CalendarAsync(s.AdminId, new(2074, 1, 2), null, true, FiscalResponsibility.All, 1, default));
        await Assert.ThrowsAsync<DomainValidationException>(() => service.CalendarAsync(s.AdminId, null, null, true, (FiscalResponsibility)99, 1, default));
        await Assert.ThrowsAsync<DomainValidationException>(() => service.CalendarAsync(s.AdminId, null, null, true, FiscalResponsibility.All, 0, default));
        var member = await db.TeamMembers.SingleAsync(x => x.Id == s.MemberId);
        db.Entry(member).Property(x => x.IsActive).CurrentValue = false;
        var client = await db.Clients.SingleAsync(x => x.Id == s.ClientId);
        db.Entry(client).Property(x => x.Status).CurrentValue = AccountingOffice.Domain.Clients.ClientStatus.Suspended;
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<DomainValidationException>(() => SaveObligation(s, ObligationDraft()));
        Assert.Equal(1, (await ReadObligation(s, draft.Id)).Obligation!.Version);
    }
    [Fact]
    public async Task Fiscal_obligation_history_is_bounded_by_version_even_with_clock_ties_and_backward_adjustment()
    {
        await using var s = await TemplateScenario();
        s.Factory.Clock.FixedNow = new DateTimeOffset(2076, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var draft = ObligationDraft(); await SaveObligation(s, draft);
        for (var i = 1; i <= 22; i++)
        {
            if (i == 22) s.Factory.Clock.FixedNow = s.Factory.Clock.UtcNow.AddDays(-1);
            await SaveObligation(s, draft with { Version = i, Title = "Versão " + (i + 1) });
        }
        var state = await ReadObligation(s, draft.Id);
        Assert.Equal(20, state.History.Count); Assert.Equal(23, state.History[0].Change!.After.Version);
        Assert.Equal(4, state.History[^1].Change!.After.Version);
        Assert.Equal("Versão 22", state.History[0].Change!.Before!.Title);
        Assert.Equal(23, state.Obligation!.Version);
    }
    [Fact]
    public async Task Fiscal_obligation_waiting_mutation_revalidates_revoked_write_access()
    {
        await using var s = await TemplateScenario();
        var draft = ObligationDraft(); string connection;
        await using (var scope = s.Factory.Services.CreateAsyncScope())
            connection = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>().Database.GetConnectionString()!;
        await using var gate = new NpgsqlConnection(connection); await gate.OpenAsync();
        await using var tx = await gate.BeginTransactionAsync();
        await using (var command = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@key,0))", gate, tx))
        { command.Parameters.AddWithValue("key", $"fiscal-obligation:{draft.Id:D}"); await command.ExecuteNonQueryAsync(); }
        var running = SaveObligation(s, draft, s.MemberId);
        try
        {
            var waiting = false; var limit = DateTimeOffset.UtcNow.AddSeconds(10);
            while (!waiting && DateTimeOffset.UtcNow < limit)
            {
                await using var scope = s.Factory.Services.CreateAsyncScope();
                waiting = await scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>().Database.SqlQuery<bool>($"""
                    SELECT EXISTS(SELECT 1 FROM pg_stat_activity WHERE {gate.ProcessID} = ANY(pg_blocking_pids(pid))) AS "Value"
                    """).SingleAsync();
                if (!waiting) await Task.Delay(20);
            }
            Assert.True(waiting);
            await using var update = s.Factory.Services.CreateAsyncScope();
            var db = update.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var member = await db.TeamMembers.SingleAsync(x => x.Id == s.MemberId);
            db.Entry(member).Property(x => x.Role).CurrentValue = AccountingOffice.Domain.Identity.TeamRole.Viewer;
            await db.SaveChangesAsync();
        }
        finally { await tx.RollbackAsync(); }
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => running);
        await using var verify = s.Factory.Services.CreateAsyncScope();
        Assert.Empty(await verify.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>().Set<FiscalObligation>().ToArrayAsync());
    }
}
