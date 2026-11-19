using System.Net;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence;
using AccountingOffice.Infrastructure.Recordings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    private static RecordingCaptureOptions RetentionOptions(string root) => new()
    { RootPath = root, HistoryEnabled = true, CleanupEnabled = true };

    private static async Task<T> WithRetentionAsync<T>(OfficeScenario s, RecordingCaptureOptions value,
        Func<RecordingRetentionService, IRecordingHistoryService, AccountingOfficeDbContext, Task<T>> action)
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>(); var options = Options.Create(value);
        var media = new LocalRecordingMediaStorage(new RecordingFinalizationStorage(new RecordingChunkStorage(options), options));
        var history = new RecordingHistoryService(db, s.Factory.Clock, media, options);
        return await action(new RecordingRetentionService(db, s.Factory.Clock, history, new RecordingCleanupStorage(options), options), history, db);
    }

    private static async Task<RecordingCaptureView> StartQuotaProbeAsync(OfficeScenario s, string root)
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var previous = await db.Set<AppointmentRecordingCapture>().AsNoTracking().OrderBy(c => c.StartedAt).FirstAsync();
        var user = await RecordingUserAsync(db, s.MemberId); var portal = await RecordingUserAsync(db, s.ContactId, true);
        var presence = new CapturePresence { Value = new("quota-probe", [new("office", user, s.MemberId, false, DateTimeOffset.UtcNow.AddHours(1)),
            new("portal", portal, s.ContactId, true, DateTimeOffset.UtcNow.AddHours(1))]) };
        var value = Options.Create(new RecordingCaptureOptions { Enabled = true, RootPath = root,
            MaximumRecordingBytes = 8388608, OfficeQuotaBytes = 8388608 });
        var service = new AppointmentRecordingCaptureService(db, s.Factory.Clock,
            scope.ServiceProvider.GetRequiredService<IAppointmentRoomAccess>(), scope.ServiceProvider.GetRequiredService<IAppointmentRecordingConsentService>(),
            presence, new RecordingChunkStorage(value), value);
        return await service.StartAsync(user, previous.AppointmentId, Guid.NewGuid(), previous.ConsentId, "office", default);
    }

    [Fact]
    public async Task Recording_removal_blocks_access_preserves_audit_and_releases_quota_only_after_cleanup()
    {
        using var media = new RecordingMediaFixture(); var bytes = await media.GenerateAsync();
        await using var s = await OfficeScenario.CreateAsync(); var id = await SeedCompletedRecordingAsync(s, media.Root, bytes);
        Assert.True(await ProcessRecordingAsync(s, FinalizationOptions(media.Root)));
        var options = RetentionOptions(media.Root);
        await Assert.ThrowsAsync<DomainConflictException>(() => StartQuotaProbeAsync(s, media.Root));
        await WithRetentionAsync(s, options, async (retention, history, db) =>
        {
            var admin = await RecordingUserAsync(db, s.AdminId); var portal = await RecordingUserAsync(db, s.ContactId, true);
            await history.ChangeAccessAsync(admin, id, s.ContactId, true, true, default);
            await Assert.ThrowsAsync<DomainValidationException>(() => retention.RequestRemovalAsync(admin, id, false, default));
            Assert.True((await history.ReadOneAsync(admin, id, default)).CanRemove);
            await retention.RequestRemovalAsync(admin, id, true, default);
            await retention.RequestRemovalAsync(admin, id, true, default); // One immutable request.
            Assert.Single(await db.Set<RecordingRemoval>().ToArrayAsync());
            Assert.Equal("RemovalPending", (await history.ReadOneAsync(admin, id, default)).State);
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => history.OpenAsync(admin, id, false, default));
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => history.ReadOneAsync(portal, id, default));
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => history.ChangeAccessAsync(admin, id, s.ContactId, true, false, default));
            Assert.Empty((await history.ReadAsync(portal, null, 0, default)).Rows);
            return true;
        });
        await Assert.ThrowsAsync<DomainConflictException>(() => StartQuotaProbeAsync(s, media.Root));
        options.CleanupEnabled = false;
        Assert.False(await WithRetentionAsync(s, options, (retention, _, _) => retention.ProcessNextAsync(default)));
        options.CleanupEnabled = true;
        await WithRetentionAsync(s, options, async (retention, history, db) =>
        {
            Assert.True(await retention.ProcessNextAsync(default)); Assert.False(await retention.ProcessNextAsync(default));
            var removal = await db.Set<RecordingRemoval>().AsNoTracking().SingleAsync();
            Assert.NotNull(removal.RemovedAt); Assert.Equal(RecordingRemovalReason.Administrator, removal.Reason);
            Assert.Equal(s.AdminId, removal.RequestedByMemberId); Assert.Equal(bytes.Length, removal.UploadBytes);
            Assert.Equal(bytes.Length, removal.ProcessingBytes);
            Assert.False(Directory.Exists(Path.Combine(media.Root, id.ToString("N"))));
            Assert.Equal("Removed", (await history.ReadOneAsync(await RecordingUserAsync(db, s.AdminId), id, default)).State);
            Assert.Equal(RecordingFinalizationState.Ready, (await db.Set<RecordingFinalization>().SingleAsync()).State);
            Assert.Single(await db.Set<AppointmentRecordingCapture>().ToArrayAsync()); Assert.Single(await db.Set<AppointmentRecordingChunk>().ToArrayAsync());
            Assert.Single(await db.Set<RecordingAccessGrant>().ToArrayAsync()); Assert.Single(await db.Set<RecordingAccessActivity>().ToArrayAsync());
            Assert.Equal(2, await db.Set<AppointmentRecordingConfirmation>().CountAsync());
            return true;
        });
        Assert.False(await ProcessRecordingAsync(s, FinalizationOptions(media.Root)));
        await Assert.ThrowsAsync<DomainConflictException>(() => new RecordingChunkStorage(Options.Create(options))
            .PutAsync(id, 1, CaptureHash(bytes), new MemoryStream(bytes), default)); // Delayed writer cannot recreate deleted files.
        Assert.NotNull(await StartQuotaProbeAsync(s, media.Root));
    }

    [Fact]
    public async Task Recording_cleanup_waits_for_an_existing_read_stream_and_keeps_its_reservation()
    {
        using var media = new RecordingMediaFixture(); var bytes = await media.GenerateAsync();
        await using var s = await OfficeScenario.CreateAsync(); var id = await SeedCompletedRecordingAsync(s, media.Root, bytes);
        Assert.True(await ProcessRecordingAsync(s, FinalizationOptions(media.Root))); var options = RetentionOptions(media.Root);
        var stream = await WithRetentionAsync(s, options, async (_, history, db) =>
            await history.OpenAsync(await RecordingUserAsync(db, s.AdminId), id, false, default));
        try
        {
            await WithRetentionAsync(s, options, async (retention, history, db) =>
            {
                var admin = await RecordingUserAsync(db, s.AdminId);
                await retention.RequestRemovalAsync(admin, id, true, default); Assert.True(await retention.ProcessNextAsync(default));
                var removal = await db.Set<RecordingRemoval>().AsNoTracking().SingleAsync();
                Assert.Null(removal.RemovedAt); Assert.Equal(RecordingRemovalFailure.InUse, removal.Failure);
                Assert.True(Directory.Exists(Path.Combine(media.Root, id.ToString("N"))));
                Assert.False(await retention.ProcessNextAsync(default)); // Persisted backoff, not a busy loop.
                await Assert.ThrowsAsync<DomainAuthorizationException>(() => history.OpenAsync(admin, id, false, default));
                return true;
            });
            Assert.Equal(bytes[0], stream.ReadByte()); stream.Seek(0, SeekOrigin.Begin);
            var buffer = new byte[4]; Assert.Equal(4, await stream.ReadAsync(buffer)); Assert.Equal(bytes[..4], buffer);
        }
        finally { await stream.DisposeAsync(); }
        s.Factory.Clock.FixedNow = s.Factory.Clock.UtcNow.AddMinutes(2);
        Assert.True(await WithRetentionAsync(s, options, (retention, _, _) => retention.ProcessNextAsync(default)));
        Assert.False(Directory.Exists(Path.Combine(media.Root, id.ToString("N"))));
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("symlink")]
    public async Task Recording_cleanup_rejects_unknown_files_and_symbolic_links_without_freeing_quota(string kind)
    {
        using var media = new RecordingMediaFixture(); var bytes = await media.GenerateAsync();
        await using var s = await OfficeScenario.CreateAsync(); var id = await SeedCompletedRecordingAsync(s, media.Root, bytes);
        Assert.True(await ProcessRecordingAsync(s, FinalizationOptions(media.Root))); var options = RetentionOptions(media.Root);
        var path = Path.Combine(media.Root, id.ToString("N")); var unknown = Path.Combine(path, "unexpected.bin");
        var external = Path.Combine(media.Root, "external.bin"); await File.WriteAllBytesAsync(external, bytes);
        if (kind == "symlink") File.CreateSymbolicLink(unknown, external); else await File.WriteAllBytesAsync(unknown, bytes);
        await WithRetentionAsync(s, options, async (retention, _, db) =>
        {
            await retention.RequestRemovalAsync(await RecordingUserAsync(db, s.AdminId), id, true, default);
            Assert.True(await retention.ProcessNextAsync(default));
            var removal = await db.Set<RecordingRemoval>().AsNoTracking().SingleAsync();
            Assert.Null(removal.RemovedAt); Assert.Equal(RecordingRemovalFailure.Storage, removal.Failure);
            Assert.True(File.Exists(unknown)); Assert.Equal(bytes, await File.ReadAllBytesAsync(external));
            return true;
        });
        await Assert.ThrowsAsync<DomainConflictException>(() => StartQuotaProbeAsync(s, media.Root));
        File.Delete(unknown); s.Factory.Clock.FixedNow = s.Factory.Clock.UtcNow.AddMinutes(2);
        Assert.True(await WithRetentionAsync(s, options, (retention, _, _) => retention.ProcessNextAsync(default)));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(external));
    }

    [Theory]
    [InlineData("ready")]
    [InlineData("failed")]
    [InlineData("interrupted")]
    public async Task Recording_retention_is_opt_in_and_snapshots_expiration_of_terminal_media(string state)
    {
        using var media = new RecordingMediaFixture();
        var bytes = state == "ready" ? await media.GenerateAsync() : WebMTestBytes;
        await using var s = await OfficeScenario.CreateAsync(); var id = await SeedCompletedRecordingAsync(s, media.Root, bytes);
        if (state != "interrupted") Assert.True(await ProcessRecordingAsync(s, FinalizationOptions(media.Root)));
        else
        {
            await using var scope = s.Factory.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var source = await db.Set<AppointmentRecordingCapture>().SingleAsync(c => c.Id == id);
            var consent = await db.Set<AppointmentRecordingConsent>().SingleAsync(c => c.Id == source.ConsentId);
            var capture = new AppointmentRecordingCapture(Guid.NewGuid(), consent, source.RecorderUserId, "interrupted", "version", "[]", s.Factory.Clock.UtcNow);
            capture.Appended(0, bytes.Length, 8388608, s.Factory.Clock.UtcNow); capture.Interrupt(s.Factory.Clock.UtcNow);
            db.Add(capture); await db.SaveChangesAsync(); id = capture.Id;
            await new RecordingChunkStorage(Options.Create(RetentionOptions(media.Root))).PutAsync(id, 0, CaptureHash(bytes), new MemoryStream(bytes), default);
        }
        s.Factory.Clock.FixedNow = s.Factory.Clock.UtcNow.AddDays(31); var options = RetentionOptions(media.Root);
        Assert.False(await WithRetentionAsync(s, options, (retention, _, _) => retention.ProcessNextAsync(default)));
        options.AutomaticRetentionEnabled = true;
        Assert.True(await WithRetentionAsync(s, options, (retention, _, _) => retention.ProcessNextAsync(default)));
        await WithRetentionAsync(s, options, async (_, _, db) =>
        {
            var removal = await db.Set<RecordingRemoval>().AsNoTracking().SingleAsync();
            Assert.Equal(id, removal.Id); Assert.NotNull(removal.RemovedAt); Assert.Null(removal.RequestedByMemberId);
            Assert.Equal(RecordingRemovalReason.RetentionExpired, removal.Reason); Assert.Equal(30, removal.RetentionDays);
            return true;
        });
    }

    [Fact]
    public async Task Recording_cleanup_recovers_after_files_are_removed_but_quota_commit_is_interrupted()
    {
        using var media = new RecordingMediaFixture(); var bytes = await media.GenerateAsync();
        await using var s = await OfficeScenario.CreateAsync(); var id = await SeedCompletedRecordingAsync(s, media.Root, bytes);
        Assert.True(await ProcessRecordingAsync(s, FinalizationOptions(media.Root))); var options = RetentionOptions(media.Root);
        await WithRetentionAsync(s, options, async (retention, _, db) =>
        { await retention.RequestRemovalAsync(await RecordingUserAsync(db, s.AdminId), id, true, default); return true; });
        await using var blocker = s.Factory.Services.CreateAsyncScope(); var blockedDb = blocker.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var office = await blockedDb.Clients.Where(c => c.Id == s.ClientId).Select(c => c.OfficeId).SingleAsync();
        await using var transaction = await blockedDb.Database.BeginTransactionAsync();
        var key = $"recording-quota:{office:N}";
        await blockedDb.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))");
        using var cancellation = new CancellationTokenSource();
        var processing = WithRetentionAsync(s, options, (retention, _, _) => retention.ProcessNextAsync(cancellation.Token));
        var path = Path.Combine(media.Root, id.ToString("N"));
        try
        {
            for (var attempt = 0; attempt < 200 && Directory.Exists(path); attempt++) await Task.Delay(25);
            Assert.False(Directory.Exists(path));
            Assert.Null((await blockedDb.Set<RecordingRemoval>().AsNoTracking().SingleAsync()).RemovedAt);
        }
        finally { cancellation.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => processing); await transaction.CommitAsync(); }
        Assert.True(await WithRetentionAsync(s, options, (retention, _, _) => retention.ProcessNextAsync(default)));
        await WithRetentionAsync(s, options, async (_, _, db) => { Assert.NotNull((await db.Set<RecordingRemoval>().SingleAsync()).RemovedAt); return true; });
    }

    [Fact]
    public async Task Recording_removal_requires_admin_confirmation_and_preserves_completed_audit_in_both_save_paths()
    {
        using var media = new RecordingMediaFixture(); var bytes = await media.GenerateAsync();
        await using var s = await OfficeScenario.CreateAsync(); var id = await SeedCompletedRecordingAsync(s, media.Root, bytes);
        Assert.True(await ProcessRecordingAsync(s, FinalizationOptions(media.Root))); var options = RetentionOptions(media.Root);
        await WithRetentionAsync(s, options, async (retention, history, db) =>
        {
            var admin = await RecordingUserAsync(db, s.AdminId); var member = await RecordingUserAsync(db, s.MemberId);
            var portal = await RecordingUserAsync(db, s.ContactId, true);
            await history.ChangeAccessAsync(admin, id, s.ContactId, true, false, default);
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => retention.RequestRemovalAsync(member, id, true, default));
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => retention.RequestRemovalAsync(portal, id, true, default));
            await retention.RequestRemovalAsync(admin, id, true, default); Assert.True(await retention.ProcessNextAsync(default));
            var removal = await db.Set<RecordingRemoval>().SingleAsync();
            db.Entry(removal).Property(r => r.RemovedAt).CurrentValue = null;
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync()); Assert.Throws<InvalidOperationException>(() => db.SaveChanges()); db.ChangeTracker.Clear();
            db.Remove(await db.Set<RecordingRemoval>().SingleAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync()); Assert.Throws<InvalidOperationException>(() => db.SaveChanges()); db.ChangeTracker.Clear();
            var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
            var migrator = db.GetService<IMigrator>();
            try
            {
                var refusal = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => migrator.MigrateAsync("AddRecordingAccess"));
                Assert.Equal("P0001", refusal.SqlState);
                Assert.Contains("Preserve a auditoria de remoção", refusal.MessageText);
                // Newer empty schemas may have been rolled back in their own transactions.
                // The protected migration and its completed evidence must remain intact.
                Assert.Contains("20261118000200_AddRecordingRemovals", await db.Database.GetAppliedMigrationsAsync());
                Assert.NotNull((await db.Set<RecordingRemoval>().AsNoTracking().SingleAsync()).RemovedAt);
            }
            finally { await migrator.MigrateAsync(); }
            Assert.Equal(applied, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
            return true;
        });
    }

    [Fact]
    public async Task Recording_removal_http_form_requires_admin_antiforgery_and_explicit_confirmation()
    {
        using var media = new RecordingMediaFixture(); var bytes = await media.GenerateAsync();
        await using var s = await OfficeScenario.CreateAsync(); var id = await SeedCompletedRecordingAsync(s, media.Root, bytes);
        Assert.True(await ProcessRecordingAsync(s, FinalizationOptions(media.Root)));
        await using var factory = RecordingHistoryFactory(s, media.Root).WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?> { ["Recordings:CleanupEnabled"] = "true" })));
        using var admin = Browser(factory); using var member = Browser(factory);
        Assert.Equal(HttpStatusCode.NoContent, (await Login(admin, "admin@example.com", "Admin#2026")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Login(member, "colega@example.com", "Colleague#2026")).StatusCode);
        var url = $"/recordings/{id}/remove";
        var html = WebUtility.HtmlDecode(await admin.GetStringAsync("/recordings")); Assert.Contains("Remover arquivos", html);
        Assert.DoesNotContain("Remover arquivos", WebUtility.HtmlDecode(await member.GetStringAsync("/recordings")));
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync(url)).StatusCode);
        var token = ExtractAntiforgeryToken(await admin.GetStringAsync(url));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(url, new FormUrlEncodedContent(new Dictionary<string, string> { ["confirmed"] = "true" }))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync(url, new FormUrlEncodedContent(new Dictionary<string, string> { ["confirmed"] = "false", ["__RequestVerificationToken"] = token }))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await admin.PostAsync(url, new FormUrlEncodedContent(new Dictionary<string, string> { ["confirmed"] = "true", ["__RequestVerificationToken"] = token }))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync($"/api/recordings/{id}/download")).StatusCode);
    }

    [Fact]
    public async Task Recording_retention_respects_the_exact_deadline_and_concurrent_workers_do_not_release_twice()
    {
        using var media = new RecordingMediaFixture(); var bytes = await media.GenerateAsync();
        await using var s = await OfficeScenario.CreateAsync(); var id = await SeedCompletedRecordingAsync(s, media.Root, bytes);
        Assert.True(await ProcessRecordingAsync(s, FinalizationOptions(media.Root)));
        var options = RetentionOptions(media.Root); options.AutomaticRetentionEnabled = true;
        s.Factory.Clock.FixedNow = s.Factory.Clock.UtcNow.AddDays(30).AddTicks(-1);
        Assert.False(await WithRetentionAsync(s, options, (retention, _, _) => retention.ProcessNextAsync(default)));
        s.Factory.Clock.FixedNow = s.Factory.Clock.UtcNow.AddTicks(1);
        var results = await Task.WhenAll(WithRetentionAsync(s, options, (retention, _, _) => retention.ProcessNextAsync(default)),
            WithRetentionAsync(s, options, (retention, _, _) => retention.ProcessNextAsync(default)));
        Assert.Single(results, result => result);
        await WithRetentionAsync(s, options, async (_, _, db) =>
        { Assert.Equal(id, (await db.Set<RecordingRemoval>().SingleAsync()).Id); Assert.NotNull((await db.Set<RecordingRemoval>().SingleAsync()).RemovedAt); return true; });
    }

    [Fact]
    public async Task Recording_removal_rejects_incomplete_uploads_and_cleanup_can_be_paused()
    {
        using var media = new RecordingMediaFixture(); await using var s = await OfficeScenario.CreateAsync();
        var id = await SeedCompletedRecordingAsync(s, media.Root, WebMTestBytes); var options = RetentionOptions(media.Root);
        await WithRetentionAsync(s, options, async (retention, history, db) =>
        {
            var admin = await RecordingUserAsync(db, s.AdminId); Assert.False((await history.ReadOneAsync(admin, id, default)).CanRemove);
            await Assert.ThrowsAsync<DomainValidationException>(() => retention.RequestRemovalAsync(admin, id, true, default));
            return true;
        });
        options.CleanupEnabled = false; options.AutomaticRetentionEnabled = true;
        await WithRetentionAsync(s, options, async (retention, _, db) =>
        {
            var admin = await RecordingUserAsync(db, s.AdminId);
            await Assert.ThrowsAsync<DomainValidationException>(() => retention.RequestRemovalAsync(admin, id, true, default));
            Assert.False(await retention.ProcessNextAsync(default)); Assert.Empty(await db.Set<RecordingRemoval>().ToArrayAsync());
            return true;
        });
    }
}
