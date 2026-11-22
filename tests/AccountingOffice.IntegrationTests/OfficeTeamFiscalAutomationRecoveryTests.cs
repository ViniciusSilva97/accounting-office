using System.Data.Common;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using AccountingOffice.Infrastructure.Routines;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Monthly_automation_revalidates_client_after_waiting_for_the_shared_routine_lock()
    {
        await using var s = await TemplateScenario();
        var state = await AuthorizeAutomation(s, new(2073, 1, 1));
        string connection;
        await using (var scope = s.Factory.Services.CreateAsyncScope())
            connection = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>().Database.GetConnectionString()!;
        await using var gate = new NpgsqlConnection(connection); await gate.OpenAsync();
        await using var tx = await gate.BeginTransactionAsync();
        var key = FormattableString.Invariant($"fiscal-routine:{s.ClientId:D}:{new DateOnly(2073, 1, 1).DayNumber}");
        await using (var command = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", gate, tx))
        { command.Parameters.AddWithValue("key", key); await command.ExecuteNonQueryAsync(); }
        var running = Processor(s).ProcessAsync(state.Policy!.Id, default);
        var waiting = false; var deadline = DateTimeOffset.UtcNow.AddSeconds(10);
        try
        {
            while (!waiting && DateTimeOffset.UtcNow < deadline)
            {
                await using var scope = s.Factory.Services.CreateAsyncScope();
                waiting = await scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>().Database.SqlQuery<bool>(
                    $"""
                    SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE {gate.ProcessID} = ANY(pg_blocking_pids(pid))) AS "Value"
                    """
                ).SingleAsync();
                if (!waiting) await Task.Delay(20);
            }
            Assert.True(waiting);
            await using (var scope = s.Factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
                var client = await db.Clients.SingleAsync(x => x.Id == s.ClientId);
                db.Entry(client).Property(x => x.Status).CurrentValue = AccountingOffice.Domain.Clients.ClientStatus.Suspended;
                await db.SaveChangesAsync();
            }
        }
        finally { await tx.RollbackAsync(); await running; }
        state = await ReadAutomation(s);
        Assert.Equal(FiscalAutomationFailure.ClientUnavailable, Assert.Single(state.Runs).Failure);
        Assert.Equal(FiscalAutomationStatus.NeedsReview, state.Policy!.Status);
        await using var verify = s.Factory.Services.CreateAsyncScope();
        Assert.False(await verify.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>().Set<FiscalRoutine>()
            .AnyAsync(x => x.Period == new DateOnly(2073, 1, 1)));
    }

    [Fact]
    public async Task Monthly_automation_rollback_retries_three_times_and_requires_new_operational_authorization()
    {
        await using var s = await TemplateScenario();
        var state = await AuthorizeAutomation(s, new(2064, 1, 1));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>().Database.ExecuteSqlRawAsync("""
                CREATE FUNCTION automation_commit_probe() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN IF NEW."Outcome" = 'Created' THEN RAISE EXCEPTION 'fictitious execution failure'; END IF; RETURN NEW; END $$;
                CREATE TRIGGER automation_commit_probe BEFORE INSERT ON fiscal_automation_runs FOR EACH ROW EXECUTE FUNCTION automation_commit_probe();
                """);
        var processor = Processor(s);
        for (var i = 0; i < 3; i++)
        {
            Assert.True(await processor.ProcessAsync(state.Policy!.Id, default));
            Assert.False(await processor.ProcessAsync(state.Policy.Id, default));
            s.Factory.Clock.FixedNow = s.Factory.Clock.UtcNow.AddMinutes(10);
        }
        state = await ReadAutomation(s);
        Assert.Equal(FiscalAutomationStatus.Failed, state.Policy!.Status);
        Assert.Equal(3, state.Policy.Attempts);
        Assert.Equal(3, state.Runs.Count);
        Assert.All(state.Runs, run => Assert.Equal(FiscalAutomationOutcome.TechnicalFailure, run.Outcome));
        Assert.Equal(new DateOnly(2064, 1, 1), state.Preparation.Configuration.Recurrence!.NextPeriod);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            Assert.False(await db.Set<FiscalRoutine>().AnyAsync(x => x.Period == new DateOnly(2064, 1, 1)));
            Assert.Equal(3, await db.Set<FiscalAutomationAttempt>().CountAsync());
            await db.Database.ExecuteSqlRawAsync("DROP TRIGGER automation_commit_probe ON fiscal_automation_runs; DROP FUNCTION automation_commit_probe();");
            var service = scope.ServiceProvider.GetRequiredService<AccountingOffice.Application.Routines.IFiscalAutomationService>();
            await service.ActivateAsync(s.AdminId, s.ClientId, AutomationDraft(state), state.Preparation.History[0].Id,
                state.Preparation.Configuration.Model.Selection, state.Preparation.Configuration.TimeZone.Id, true, default);
        }
        Assert.True(await processor.ProcessAsync(state.Policy.Id, default));
        state = await ReadAutomation(s);
        Assert.Equal(4, state.Runs.Count);
        Assert.Equal(new DateOnly(2064, 2, 1), state.Preparation.Configuration.Recurrence!.NextPeriod);
    }
    [Fact]
    public async Task Monthly_automation_cancellation_leaves_a_recoverable_lease_for_a_new_processor()
    {
        await using var s = await TemplateScenario();
        var state = await AuthorizeAutomation(s, new(2065, 1, 1));
        string connection;
        await using (var scope = s.Factory.Services.CreateAsyncScope())
            connection = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>().Database.GetConnectionString()!;
        await using var gate = new NpgsqlConnection(connection);
        await gate.OpenAsync();
        await using var tx = await gate.BeginTransactionAsync();
        var key = FormattableString.Invariant($"fiscal-routine:{s.ClientId:D}:{new DateOnly(2065, 1, 1).DayNumber}");
        await using (var command = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", gate, tx))
        { command.Parameters.AddWithValue("key", key); await command.ExecuteNonQueryAsync(); }
        using var cancel = new CancellationTokenSource();
        var processing = Processor(s).ProcessAsync(state.Policy!.Id, cancel.Token);
        var limit = DateTimeOffset.UtcNow.AddSeconds(10);
        while ((await ReadAutomation(s)).Policy!.Status != FiscalAutomationStatus.Processing && DateTimeOffset.UtcNow < limit)
            await Task.Delay(20);
        Assert.Equal(FiscalAutomationStatus.Processing, (await ReadAutomation(s)).Policy!.Status);
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => processing);
        await tx.RollbackAsync();
        Assert.Empty((await ReadAutomation(s)).Runs);
        var restarted = Processor(s);
        Assert.False(await restarted.ProcessAsync(state.Policy.Id, default));
        s.Factory.Clock.FixedNow = s.Factory.Clock.UtcNow.AddMinutes(2).AddSeconds(1);
        Assert.False(await restarted.ProcessAsync(state.Policy.Id, default));
        Assert.Equal(FiscalAutomationOutcome.LeaseExpired, Assert.Single((await ReadAutomation(s)).Runs).Outcome);
        s.Factory.Clock.FixedNow = s.Factory.Clock.UtcNow.AddMinutes(1).AddSeconds(1);
        Assert.True(await restarted.ProcessAsync(state.Policy.Id, default));
        state = await ReadAutomation(s);
        Assert.Equal(2, state.Runs.Count);
        Assert.Equal(new DateOnly(2065, 2, 1), state.Preparation.Configuration.Recurrence!.NextPeriod);
    }
    [Fact]
    public async Task Monthly_automation_lost_commit_response_does_not_overwrite_success_or_rewind_cursor()
    {
        await using var s = await TemplateScenario();
        var state = await AuthorizeAutomation(s, new(2066, 1, 1));
        string connection;
        await using (var scope = s.Factory.Services.CreateAsyncScope())
            connection = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>().Database.GetConnectionString()!;
        var probe = new LostAutomationCommitResponse();
        await using var host = s.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<AccountingOfficeDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AccountingOfficeDbContext>>();
            services.AddDbContext<AccountingOfficeDbContext>(o => o.UseNpgsql(connection).AddInterceptors(probe));
        }));
        var processor = new FiscalAutomationProcessor(host.Services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new FiscalAutomationOptions { Enabled = true }));
        Assert.True(await processor.ProcessAsync(state.Policy!.Id, default));
        Assert.True(probe.Thrown);
        state = await ReadAutomation(s);
        Assert.Equal(FiscalAutomationOutcome.Created, Assert.Single(state.Runs).Outcome);
        Assert.Equal(new DateOnly(2066, 2, 1), state.Preparation.Configuration.Recurrence!.NextPeriod);
        Assert.False(await processor.ProcessAsync(state.Policy!.Id, default));
    }
    private sealed class LostAutomationCommitResponse : DbTransactionInterceptor
    {
        public bool Thrown { get; private set; }
        public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            if (!Thrown && eventData.Context!.ChangeTracker.Entries<FiscalAutomationRun>()
                .Any(x => x.Entity.Outcome == FiscalAutomationOutcome.Created))
            { Thrown = true; throw new InvalidOperationException("Fictitious response lost after commit"); }
            return Task.CompletedTask;
        }
    }
    [Fact]
    public async Task Monthly_automation_existing_routine_backlog_limit_and_worker_preserve_history()
    {
        await using var s = await TemplateScenario(completedFiscal: true);
        var state = await AuthorizeAutomation(s, new(2026, 11, 1), months: 2);
        s.Factory.Clock.FixedNow = new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var options = s.Factory.Services.GetRequiredService<IOptions<FiscalAutomationOptions>>().Value;
        options.Enabled = true;
        using var worker = new FiscalAutomationWorker(s.Factory.Services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new FiscalAutomationOptions { Enabled = true, PollIntervalSeconds = 1 }), NullLogger<FiscalAutomationWorker>.Instance);
        await worker.StartAsync(default);
        try
        {
            var limit = DateTimeOffset.UtcNow.AddSeconds(10);
            while ((await ReadAutomation(s)).Runs.Count < 3 && DateTimeOffset.UtcNow < limit) await Task.Delay(50);
            state = await ReadAutomation(s);
            Assert.Equal(3, state.Runs.Count);
        }
        finally { await worker.StopAsync(default); options.Enabled = false; }
        Assert.Contains(state.Runs, x => x.Outcome == FiscalAutomationOutcome.Existing && x.Period == new DateOnly(2026, 11, 1));
        Assert.Equal(new DateOnly(2027, 2, 1), state.Preparation.Configuration.Recurrence!.NextPeriod);
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var old = await scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>().Set<FiscalRoutine>()
            .SingleAsync(x => x.ClientId == s.ClientId && x.Period == new DateOnly(2026, 11, 1));
        Assert.True(old.IsComplete); Assert.Equal(s.MemberId, old.AssigneeId); Assert.Equal(new DateOnly(2000, 1, 1), old.DueDate);
    }
}
