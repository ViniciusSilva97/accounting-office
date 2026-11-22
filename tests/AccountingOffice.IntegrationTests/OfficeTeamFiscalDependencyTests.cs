using System.Net;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Common;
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
    private static readonly DateOnly DependencyMonth = new(2074, 2, 1);
    private static async Task DependencyRoutine(OfficeScenario s, DateOnly period, int steps = 0)
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>();
        await service.StartAsync(s.AdminId, s.ClientId, period, default);
        for (var i = 0; i < steps; i++) await service.CompleteAsync(s.AdminId, s.ClientId, period, (FiscalRoutineStep)i, default);
    }
    private static async Task AddDependency(OfficeScenario s, Guid id, Guid? actor = null, DateOnly? previous = null, string reason = "Conferência anterior")
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IFiscalRoutineDependencyService>().AddDependencyAsync(actor ?? s.AdminId,
            s.ClientId, DependencyMonth, id, previous ?? DependencyMonth.AddMonths(-1), reason, default);
    }
    private static async Task CancelDependency(OfficeScenario s, Guid id, string reason = "Dependência dispensada")
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IFiscalRoutineDependencyService>().CancelDependencyAsync(s.AdminId,
            s.ClientId, DependencyMonth, id, reason, default);
    }
    private static async Task ReleaseDependencyTarget(OfficeScenario s, Guid? actor = null)
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>().CompleteAsync(actor ?? s.AdminId,
            s.ClientId, DependencyMonth, FiscalRoutineStep.ReleaseForExternalProcessing, default);
    }
    private static async Task<FiscalDependencies> Dependencies(OfficeScenario s, Guid? actor = null, int page = 1)
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IFiscalRoutineDependencyService>().ReadDependenciesAsync(actor ?? s.AdminId,
            s.ClientId, DependencyMonth, page, default);
    }

    [Fact]
    public async Task Fiscal_dependency_http_gate_and_prior_release_preserve_three_steps_and_history()
    {
        await using var s = await TemplateScenario();
        await DependencyRoutine(s, DependencyMonth.AddMonths(-1)); await DependencyRoutine(s, DependencyMonth);
        var path = $"/clients/{s.ClientId}/fiscal-dependencies?competencia=2074-02";
        using var anonymous = Browser(s.Factory);
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync(path)).StatusCode);
        var response = await s.Admin.GetAsync(path); Assert.True(response.Headers.CacheControl?.NoStore);
        var token = ExtractAntiforgeryToken(await response.Content.ReadAsStringAsync()); var id = Guid.NewGuid();
        Dictionary<string, string> Fields(string? csrf) => new()
        { ["linkId"] = id.ToString(), ["anterior"] = "2074-01", ["reason"] = "<script>ficticio</script>", ["__RequestVerificationToken"] = csrf ?? "" };
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Admin.PostAsync(path + "&handler=Add", new FormUrlEncodedContent(Fields(null)))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await s.Admin.PostAsync(path + "&handler=Add", new FormUrlEncodedContent(Fields(token)))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await s.Admin.PostAsync(path + "&handler=Add", new FormUrlEncodedContent(Fields(token)))).StatusCode);
        Assert.DoesNotContain("<script>ficticio</script>", await s.Admin.GetStringAsync(path));
        await DependencyRoutine(s, DependencyMonth, 2);
        await Assert.ThrowsAsync<DomainValidationException>(() => ReleaseDependencyTarget(s));
        Assert.Equal(1, (await Dependencies(s)).BlockedCount);
        await DependencyRoutine(s, DependencyMonth.AddMonths(-1), 3);
        await ReleaseDependencyTarget(s); await ReleaseDependencyTarget(s);
        var state = await Dependencies(s); Assert.Single(state.Rows); Assert.Equal(0, state.BlockedCount); Assert.False(state.CanChange);
        Assert.True(state.Rows[0].PrerequisiteComplete);
        await Assert.ThrowsAsync<DomainConflictException>(() => CancelDependency(s, id));
        await Assert.ThrowsAsync<DomainConflictException>(() => AddDependency(s, Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Admin.GetAsync(path + "&pagina=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Admin.GetAsync(path.Replace("2074-02", "inválida"))).StatusCode);
        var history = WebUtility.HtmlDecode(await s.Admin.GetStringAsync($"/clients/{s.ClientId}/fiscal-routine/history?competencia=2074-02"));
        Assert.Contains("Dependência registrada", history); Assert.Contains("ficticio", history);
    }

    [Fact]
    public async Task Fiscal_dependency_cancellation_is_audited_without_delete_and_can_be_replaced()
    {
        await using var s = await TemplateScenario(completedFiscal: true);
        await DependencyRoutine(s, DependencyMonth.AddMonths(-1)); await DependencyRoutine(s, DependencyMonth, 2);
        var id = Guid.NewGuid(); await AddDependency(s, id);
        await Assert.ThrowsAsync<DomainValidationException>(() => CancelDependency(s, id, " "));
        await CancelDependency(s, id); await CancelDependency(s, id);
        await Assert.ThrowsAsync<DomainConflictException>(() => CancelDependency(s, id, "Outro motivo"));
        await Assert.ThrowsAsync<DomainConflictException>(() => AddDependency(s, id));
        var replacement = Guid.NewGuid(); await AddDependency(s, replacement); await CancelDependency(s, replacement);
        await ReleaseDependencyTarget(s); await CancelDependency(s, replacement);
        var state = await Dependencies(s); Assert.Equal(2, state.Rows.Count); Assert.Equal(0, state.BlockedCount);
        Assert.All(state.Rows, x => Assert.NotNull(x.Link.CancelledAt));
        await using var scope = s.Factory.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        Assert.Equal(4, await db.AuditEvents.CountAsync(x => x.Action.StartsWith("fiscal_routine.dependency_")));
        var old = await db.Set<FiscalRoutine>().SingleAsync(x => x.ClientId == s.ClientId && x.Period == new DateOnly(2026,11,1));
        Assert.True(old.IsComplete); Assert.Equal(1, old.WorkflowVersion); Assert.Equal(3, old.TotalSteps);
    }

    [Fact]
    public async Task Fiscal_dependency_racing_add_and_release_cannot_both_succeed()
    {
        await using var s = await TemplateScenario();
        await DependencyRoutine(s, DependencyMonth.AddMonths(-1)); await DependencyRoutine(s, DependencyMonth, 2);
        async Task<bool> Attempt(Func<Task> action)
        {
            try { await action(); return true; }
            catch (DomainConflictException) { return false; }
            catch (DomainValidationException) { return false; }
        }
        var result = await Task.WhenAll(Attempt(() => AddDependency(s, Guid.NewGuid())), Attempt(() => ReleaseDependencyTarget(s)));
        Assert.Single(result, x => x);
        var state = await Dependencies(s);
        Assert.Equal(result[0] ? 1 : 0, state.BlockedCount);
        Assert.Equal(result[0], state.CanChange);
    }

    [Fact]
    public async Task Fiscal_dependency_repetition_invalid_periods_and_current_permissions_are_enforced()
    {
        await using var s = await TemplateScenario();
        await DependencyRoutine(s, DependencyMonth.AddMonths(-1)); await DependencyRoutine(s, DependencyMonth);
        var id = Guid.NewGuid(); await Task.WhenAll(AddDependency(s, id), AddDependency(s, id));
        Assert.Single((await Dependencies(s)).Rows);
        await Assert.ThrowsAsync<DomainConflictException>(() => AddDependency(s, Guid.NewGuid()));
        await Assert.ThrowsAsync<DomainValidationException>(() => AddDependency(s, Guid.NewGuid(), previous: DependencyMonth));
        await Assert.ThrowsAsync<DomainValidationException>(() => AddDependency(s, Guid.NewGuid(), previous: DependencyMonth.AddMonths(1)));
        await Assert.ThrowsAsync<DomainNotFoundException>(() => AddDependency(s, Guid.NewGuid(), previous: DependencyMonth.AddMonths(-2)));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => AddDependency(s, Guid.NewGuid(), s.ContactId));
        await using var scope = s.Factory.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var foreign = await db.TeamMembers.SingleAsync(x => x.Email == "foreign@example.com");
        db.Entry(foreign).Property(x => x.IsActive).CurrentValue = true; await db.SaveChangesAsync();
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Dependencies(s, foreign.Id));
        var member = await db.TeamMembers.SingleAsync(x => x.Id == s.MemberId);
        db.Entry(member).Property(x => x.Role).CurrentValue = TeamRole.Viewer; await db.SaveChangesAsync();
        Assert.Single((await Dependencies(s, s.MemberId)).Rows);
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => AddDependency(s, Guid.NewGuid(), s.MemberId));
        var assignment = await db.ClientAssignments.SingleAsync(x => x.ClientId == s.ClientId && x.UserId == s.MemberId && x.RevokedAt == null);
        db.Entry(assignment).Property(x => x.RevokedAt).CurrentValue = DateTimeOffset.UtcNow; await db.SaveChangesAsync();
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Dependencies(s, s.MemberId));
    }

    [Fact]
    public async Task Fiscal_dependency_migration_audit_failure_and_immutable_markers_are_recoverable()
    {
        await using var s = await TemplateScenario();
        await DependencyRoutine(s, DependencyMonth.AddMonths(-1)); await DependencyRoutine(s, DependencyMonth);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>(); var m = db.GetService<IMigrator>();
            await m.MigrateAsync("AddFiscalObligations"); await m.MigrateAsync();
            await db.Database.ExecuteSqlRawAsync("""
                CREATE FUNCTION dependency_audit_probe() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN IF NEW."Action" LIKE 'fiscal_routine.dependency_%' THEN RAISE EXCEPTION 'fictitious audit failure'; END IF; RETURN NEW; END $$;
                CREATE TRIGGER dependency_audit_probe BEFORE INSERT ON audit_events FOR EACH ROW EXECUTE FUNCTION dependency_audit_probe();
                """);
        }
        var id = Guid.NewGuid(); await Assert.ThrowsAsync<DbUpdateException>(() => AddDependency(s, id));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            Assert.Empty(await db.Set<FiscalRoutineDependency>().ToArrayAsync());
            await db.Database.ExecuteSqlRawAsync("DROP TRIGGER dependency_audit_probe ON audit_events; DROP FUNCTION dependency_audit_probe();");
        }
        await AddDependency(s, id); await CancelDependency(s, id);
        foreach (var field in new[] { "delete", "Reason", "CancelledAt", "CancellationReason", "PrerequisitePeriod" })
        foreach (var sync in new[] { false, true })
        {
            await using var scope = s.Factory.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var link = await db.Set<FiscalRoutineDependency>().SingleAsync();
            if (field == "delete") db.Remove(link);
            else if (field == "CancelledAt") db.Entry(link).Property(x => x.CancelledAt).CurrentValue = null;
            else if (field == "PrerequisitePeriod") db.Entry(link).Property(x => x.PrerequisitePeriod).CurrentValue = link.PrerequisitePeriod.AddMonths(-1);
            else db.Entry(link).Property(field).CurrentValue = "Reescrito";
            if (sync) Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
            else await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
        await using var verify = s.Factory.Services.CreateAsyncScope(); var check = verify.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var failure = await Assert.ThrowsAsync<PostgresException>(() => check.GetService<IMigrator>().MigrateAsync("AddFiscalObligations"));
        Assert.Contains("Preserve as dependências", failure.MessageText);
        await check.GetService<IMigrator>().MigrateAsync();
        var bad = await Assert.ThrowsAsync<PostgresException>(() => check.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE fiscal_routine_dependencies SET "PrerequisitePeriod" = DATE '2073-12-01' WHERE "Id" = {id}"""));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, bad.SqlState);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Fiscal_dependency_waiting_write_revalidates_role_even_with_tracked_actor(bool release)
    {
        await using var s = await TemplateScenario();
        await DependencyRoutine(s, DependencyMonth.AddMonths(-1)); await DependencyRoutine(s, DependencyMonth, 2);
        await using var operation = s.Factory.Services.CreateAsyncScope();
        var db = operation.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        // Deliberately retain a previously authorized actor/client in this same context.
        await db.TeamMembers.SingleAsync(x => x.Id == s.MemberId);
        await db.Clients.Include(x => x.Assignments).SingleAsync(x => x.Id == s.ClientId);
        await using var gate = new NpgsqlConnection(db.Database.GetConnectionString()); await gate.OpenAsync();
        await using var tx = await gate.BeginTransactionAsync();
        var key = FormattableString.Invariant($"fiscal-routine:{s.ClientId:D}:{DependencyMonth.DayNumber}");
        await using (var command = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@key,0))", gate, tx))
        { command.Parameters.AddWithValue("key", key); await command.ExecuteNonQueryAsync(); }
        var pending = release
            ? operation.ServiceProvider.GetRequiredService<IFiscalRoutineService>().CompleteAsync(s.MemberId, s.ClientId,
                DependencyMonth, FiscalRoutineStep.ReleaseForExternalProcessing, default)
            : operation.ServiceProvider.GetRequiredService<IFiscalRoutineDependencyService>().AddDependencyAsync(s.MemberId, s.ClientId,
                DependencyMonth, Guid.NewGuid(), DependencyMonth.AddMonths(-1), "Conferência", default);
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
            var write = update.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var member = await write.TeamMembers.SingleAsync(x => x.Id == s.MemberId);
            write.Entry(member).Property(x => x.Role).CurrentValue = TeamRole.Viewer; await write.SaveChangesAsync();
        }
        finally { await tx.RollbackAsync(); }
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => pending);
        await using var verify = s.Factory.Services.CreateAsyncScope(); var check = verify.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        Assert.Empty(await check.Set<FiscalRoutineDependency>().ToArrayAsync());
        Assert.Equal(2, await check.Set<FiscalRoutine>().Where(x => x.ClientId == s.ClientId && x.Period == DependencyMonth)
            .Select(x => x.CompletedSteps).SingleAsync());
    }

    [Fact]
    public async Task Fiscal_dependency_active_limit_and_pagination_preserve_cancelled_history_and_global_block_count()
    {
        await using var s = await TemplateScenario(); await DependencyRoutine(s, DependencyMonth);
        var active = new List<Guid>();
        for (var i = 1; i <= 21; i++)
        {
            var earlier = DependencyMonth.AddMonths(-i); await DependencyRoutine(s, earlier);
            if (i <= 20)
            {
                var id = Guid.NewGuid(); active.Add(id); await AddDependency(s, id, previous: earlier);
            }
        }
        Assert.Equal(20, (await Dependencies(s)).BlockedCount);
        await Assert.ThrowsAsync<DomainValidationException>(() => AddDependency(s, Guid.NewGuid(), previous: DependencyMonth.AddMonths(-21)));
        foreach (var id in active) await CancelDependency(s, id);
        for (var i = 0; i < 32; i++)
        {
            var id = Guid.NewGuid(); await AddDependency(s, id); await CancelDependency(s, id);
        }
        // A blocked item outside a requested page still participates in the gate and count.
        await AddDependency(s, Guid.NewGuid());
        var first = await Dependencies(s); var next = await Dependencies(s, page: 2);
        Assert.Equal(50, first.Rows.Count); Assert.True(first.HasNext);
        Assert.Equal(3, next.Rows.Count); Assert.False(next.HasNext);
        Assert.Empty(first.Rows.Select(x => x.Link.Id).Intersect(next.Rows.Select(x => x.Link.Id)));
        Assert.Equal(1, next.BlockedCount);
    }

}
