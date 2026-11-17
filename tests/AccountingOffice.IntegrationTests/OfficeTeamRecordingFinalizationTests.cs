using AccountingOffice.Domain.Appointments;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Infrastructure.Persistence;
using AccountingOffice.Infrastructure.Recordings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    // Independent fixture setup, not a call to another functional test. It models a completed legacy upload.
    private static async Task<Guid> SeedCompletedRecordingAsync(OfficeScenario s, string root, byte[] bytes)
    {
        var room = await AdmittedRoomAsync(s);
        using var portal = await AppointmentPortalBrowserAsync(s.Factory, s.ClientId, s.ContactId);
        var consentId = Guid.NewGuid();
        await WithConsentsAsync(s, service => service.RequestConsentAsync(s.MemberId, room.Id, consentId, default));
        await WithConsentsAsync(s, service => service.ConfirmConsentOfficeAsync(s.MemberId, room.Id, consentId, AppointmentRecordingConsent.CurrentPolicyVersion, default));
        await WithConsentsAsync(s, service => service.ConfirmConsentPortalAsync(s.ClientId, s.ContactId, room.Id, consentId, AppointmentRecordingConsent.CurrentPolicyVersion, default));
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var consent = await db.Set<AppointmentRecordingConsent>().SingleAsync(c => c.Id == consentId);
        var user = await db.Users.Where(u => u.TeamMemberId == s.MemberId).Select(u => u.Id).SingleAsync();
        var capture = new AppointmentRecordingCapture(Guid.NewGuid(), consent, user, "fixture-connection", "fixture-presence", "[]", room.Start);
        db.Add(capture); await db.SaveChangesAsync();
        var storage = new RecordingChunkStorage(Options.Create(FinalizationOptions(root)));
        using var input = new MemoryStream(bytes);
        await storage.PutAsync(capture.Id, 0, CaptureHash(bytes), input, default);
        capture.Appended(0, bytes.Length, 268435456, room.Start);
        capture.Seal(room.Start.AddSeconds(2));
        capture.Complete(1, bytes.Length, CaptureManifest(bytes), room.Start.AddSeconds(3));
        db.Add(new AppointmentRecordingChunk(capture.Id, 0, bytes.Length, CaptureHash(bytes)));
        await db.SaveChangesAsync();
        s.Factory.Clock.FixedNow = room.Start.AddSeconds(3);
        return capture.Id;
    }

    private static RecordingCaptureOptions FinalizationOptions(string root) => new()
    { Enabled = true, FinalizationEnabled = true, RootPath = root };

    private static async Task<bool> ProcessRecordingAsync(OfficeScenario s, RecordingCaptureOptions options,
        IRecordingMediaValidator? validator = null, CancellationToken ct = default)
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var value = Options.Create(options);
        return await new RecordingFinalizationService(scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>(), s.Factory.Clock,
            new RecordingFinalizationStorage(new RecordingChunkStorage(value), value),
            validator ?? new FfmpegRecordingMediaValidator(value), value).ProcessNextAsync(ct);
    }

    private static async Task<RecordingFinalization> ReadFinalizationAsync(OfficeScenario s, Guid id)
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>().Set<RecordingFinalization>()
            .AsNoTracking().SingleAsync(j => j.Id == id);
    }

    [Fact]
    public async Task Completed_legacy_upload_is_backfilled_decoded_and_atomically_stored_once()
    {
        using var media = new RecordingMediaFixture();
        var bytes = await media.GenerateAsync();
        await using var s = await OfficeScenario.CreateAsync();
        var id = await SeedCompletedRecordingAsync(s, media.Root, bytes);
        var options = FinalizationOptions(media.Root);
        Assert.True(await ProcessRecordingAsync(s, options));
        var job = await ReadFinalizationAsync(s, id);
        Assert.Equal(RecordingFinalizationState.Ready, job.State); Assert.Equal(1, job.Attempts);
        Assert.Equal(bytes.Length, job.ReservedBytes); Assert.Equal(CaptureHash(bytes), job.MediaHash);
        Assert.Equal(64, job.DecoderBuildHash!.Length);
        Assert.Equal(RecordingFinalization.CurrentValidationPolicy, job.ValidationPolicy);
        Assert.True(job.VideoFrames > 0); Assert.True(job.AudioFrames > 0);
        var storage = new RecordingFinalizationStorage(new RecordingChunkStorage(Options.Create(options)), Options.Create(options));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(storage.PathFor(id, 1, true)));
        Assert.False(File.Exists(storage.PathFor(id, 1, false)));
        if (!OperatingSystem.IsWindows())
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(storage.PathFor(id, 1, true)));
        Assert.False(await ProcessRecordingAsync(s, options));
        await using var check = s.Factory.Services.CreateAsyncScope();
        var db = check.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var source = await db.Set<AppointmentRecordingCapture>().AsNoTracking().SingleAsync(c => c.Id == id);
        Assert.Equal(RecordingCaptureState.AwaitingValidation, source.State);
        Assert.Equal(CaptureManifest(bytes), source.ManifestHash);
        var uploadView = await check.ServiceProvider.GetRequiredService<IAppointmentRecordingCaptureService>()
            .StatusOfficeAsync(s.MemberId, source.AppointmentId, default);
        Assert.Equal("AwaitingValidation", uploadView!.State); // Media readiness does not grant a historical access route.
        Assert.Single(await db.Set<AppointmentRecordingChunk>().Where(c => c.CaptureId == id).ToArrayAsync());
        var saved = await db.Set<RecordingFinalization>().SingleAsync(j => j.Id == id);
        db.Entry(saved).Property(j => j.MediaHash).CurrentValue = new string('a', 64);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Header_only_and_truncated_uploads_fail_without_publishing_media(bool truncated)
    {
        using var media = new RecordingMediaFixture();
        var full = truncated ? await media.GenerateAsync() : WebMTestBytes;
        var bytes = truncated ? full[..(full.Length / 2)] : full;
        await using var s = await OfficeScenario.CreateAsync();
        var id = await SeedCompletedRecordingAsync(s, media.Root, bytes);
        Assert.True(await ProcessRecordingAsync(s, FinalizationOptions(media.Root)));
        var job = await ReadFinalizationAsync(s, id);
        Assert.Equal(RecordingFinalizationState.Failed, job.State);
        Assert.Equal(RecordingFinalizationFailure.InvalidMedia, job.Failure);
        Assert.Null(job.MediaHash); Assert.Equal(1, job.Attempts);
        Assert.Empty(Directory.GetFiles(Path.Combine(media.Root, id.ToString("N"), "finalization"), "*"));
        Assert.Single(Directory.GetFiles(Path.Combine(media.Root, id.ToString("N")), "*.chunk"));
    }

    [Fact]
    public async Task Restart_removes_unreferenced_attempts_and_retries_the_persisted_job()
    {
        using var media = new RecordingMediaFixture();
        var bytes = await media.GenerateAsync();
        await using var s = await OfficeScenario.CreateAsync();
        var id = await SeedCompletedRecordingAsync(s, media.Root, bytes);
        var options = Options.Create(FinalizationOptions(media.Root));
        var storage = new RecordingFinalizationStorage(new RecordingChunkStorage(options), options);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var source = await db.Set<AppointmentRecordingCapture>().SingleAsync(c => c.Id == id);
            var job = new RecordingFinalization(source, s.Factory.Clock.UtcNow);
            job.Begin(s.Factory.Clock.UtcNow); db.Add(job); await db.SaveChangesAsync();
        }
        Directory.CreateDirectory(Path.GetDirectoryName(storage.PathFor(id, 1, false))!);
        await File.WriteAllTextAsync(storage.PathFor(id, 1, false), "orphan partial");
        await File.WriteAllTextAsync(storage.PathFor(id, 1, true), "orphan promoted before DB commit");
        Assert.True(await ProcessRecordingAsync(s, options.Value));
        var saved = await ReadFinalizationAsync(s, id);
        Assert.Equal(RecordingFinalizationState.Ready, saved.State); Assert.Equal(2, saved.Attempts);
        Assert.Equal(2L * bytes.Length, saved.ReservedBytes);
        Assert.False(File.Exists(storage.PathFor(id, 1, false))); Assert.False(File.Exists(storage.PathFor(id, 1, true)));
        Assert.True(File.Exists(storage.PathFor(id, 2, true)));
    }

    [Fact]
    public async Task Stored_copy_changed_during_inspection_cannot_be_promoted()
    {
        using var media = new RecordingMediaFixture();
        var bytes = await media.GenerateAsync();
        await using var s = await OfficeScenario.CreateAsync();
        var id = await SeedCompletedRecordingAsync(s, media.Root, bytes);
        Assert.True(await ProcessRecordingAsync(s, FinalizationOptions(media.Root), new MutatingRecordingValidator()));
        var result = await ReadFinalizationAsync(s, id);
        Assert.Equal(RecordingFinalizationState.Failed, result.State);
        Assert.Equal(RecordingFinalizationFailure.InvalidMedia, result.Failure);
        Assert.Null(result.MediaHash);
        Assert.Empty(Directory.GetFiles(Path.Combine(media.Root, id.ToString("N"), "finalization"), "*"));
    }

    [Fact]
    public async Task Concurrent_processors_cannot_decode_or_finalize_the_same_capture_twice()
    {
        using var media = new RecordingMediaFixture();
        var bytes = await media.GenerateAsync();
        await using var s = await OfficeScenario.CreateAsync();
        var id = await SeedCompletedRecordingAsync(s, media.Root, bytes);
        var options = FinalizationOptions(media.Root);
        var validator = new WaitingRecordingValidator(new FfmpegRecordingMediaValidator(Options.Create(options)));
        var first = ProcessRecordingAsync(s, options, validator);
        try
        {
            await validator.Entered.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.False(await ProcessRecordingAsync(s, options));
        }
        finally { validator.Release.TrySetResult(); }
        Assert.True(await first);
        var saved = await ReadFinalizationAsync(s, id);
        Assert.Equal(RecordingFinalizationState.Ready, saved.State); Assert.Equal(1, saved.Attempts);
    }

    [Fact]
    public async Task Host_interruption_leaves_a_recoverable_job_and_no_temporary_file()
    {
        using var media = new RecordingMediaFixture();
        var bytes = await media.GenerateAsync();
        await using var s = await OfficeScenario.CreateAsync();
        var id = await SeedCompletedRecordingAsync(s, media.Root, bytes);
        var options = FinalizationOptions(media.Root);
        var validator = new WaitingRecordingValidator(new FfmpegRecordingMediaValidator(Options.Create(options)));
        using var cancellation = new CancellationTokenSource();
        var processing = ProcessRecordingAsync(s, options, validator, cancellation.Token);
        try { await validator.Entered.Task.WaitAsync(TimeSpan.FromSeconds(15)); }
        finally { cancellation.Cancel(); }
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => processing);
        Assert.Equal(RecordingFinalizationState.Processing, (await ReadFinalizationAsync(s, id)).State);
        Assert.Empty(Directory.GetFiles(Path.Combine(media.Root, id.ToString("N"), "finalization"), "*.partial"));
        Assert.True(await ProcessRecordingAsync(s, options));
        var saved = await ReadFinalizationAsync(s, id);
        Assert.Equal(RecordingFinalizationState.Ready, saved.State); Assert.Equal(2, saved.Attempts);
    }

    [Fact]
    public async Task Storage_failure_is_sanitized_and_retry_preserves_the_original_upload()
    {
        using var media = new RecordingMediaFixture();
        var bytes = await media.GenerateAsync();
        await using var s = await OfficeScenario.CreateAsync();
        var id = await SeedCompletedRecordingAsync(s, media.Root, bytes);
        var blocked = Path.Combine(media.Root, id.ToString("N"), "finalization");
        await File.WriteAllTextAsync(blocked, "simulate storage obstruction");
        Assert.True(await ProcessRecordingAsync(s, FinalizationOptions(media.Root)));
        var failed = await ReadFinalizationAsync(s, id);
        Assert.Equal(RecordingFinalizationState.Pending, failed.State);
        Assert.Equal(RecordingFinalizationFailure.Storage, failed.Failure); Assert.Null(failed.MediaHash);
        Assert.False(await ProcessRecordingAsync(s, FinalizationOptions(media.Root)));
        File.Delete(blocked); s.Factory.Clock.FixedNow = s.Factory.Clock.UtcNow.AddSeconds(31);
        Assert.True(await ProcessRecordingAsync(s, FinalizationOptions(media.Root)));
        Assert.Equal(RecordingFinalizationState.Ready, (await ReadFinalizationAsync(s, id)).State);
    }

    [Fact]
    public async Task Quota_wait_does_not_start_decoding_or_reserve_an_unavailable_copy()
    {
        using var media = new RecordingMediaFixture();
        await using var s = await OfficeScenario.CreateAsync();
        var id = await SeedCompletedRecordingAsync(s, media.Root, WebMTestBytes);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var source = await db.Set<AppointmentRecordingCapture>().SingleAsync(c => c.Id == id);
            var consent = await db.Set<AppointmentRecordingConsent>().SingleAsync(c => c.Id == source.ConsentId);
            db.Add(new AppointmentRecordingCapture(Guid.NewGuid(), consent, source.RecorderUserId, "another", "version", "[]", source.StartedAt));
            await db.SaveChangesAsync();
        }
        var options = FinalizationOptions(media.Root);
        options.MaximumRecordingBytes = 8388608; options.OfficeQuotaBytes = 8388608;
        var validator = new RejectUnexpectedRecordingValidation();
        Assert.True(await ProcessRecordingAsync(s, options, validator));
        var saved = await ReadFinalizationAsync(s, id);
        Assert.Equal(RecordingFinalizationState.Pending, saved.State);
        Assert.Equal(RecordingFinalizationFailure.Quota, saved.Failure);
        Assert.Equal(0, saved.Attempts); Assert.Equal(0, saved.ReservedBytes); Assert.False(validator.Called);
        Assert.False(Directory.Exists(Path.Combine(media.Root, id.ToString("N"), "finalization")));
    }

    [Fact]
    public async Task Validation_timeouts_persist_bounded_retries_and_never_become_ready()
    {
        using var media = new RecordingMediaFixture();
        await using var s = await OfficeScenario.CreateAsync();
        var id = await SeedCompletedRecordingAsync(s, media.Root, WebMTestBytes);
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            Assert.True(await ProcessRecordingAsync(s, FinalizationOptions(media.Root), new TimedOutRecordingValidator()));
            var saved = await ReadFinalizationAsync(s, id);
            Assert.Equal(attempt, saved.Attempts);
            Assert.Equal(RecordingFinalizationFailure.Timeout, saved.Failure);
            Assert.Null(saved.MediaHash);
            s.Factory.Clock.FixedNow = s.Factory.Clock.UtcNow.AddSeconds(31);
        }
        var final = await ReadFinalizationAsync(s, id);
        Assert.Equal(RecordingFinalizationState.Failed, final.State);
        Assert.Equal(3L * WebMTestBytes.Length, final.ReservedBytes);
        Assert.False(await ProcessRecordingAsync(s, FinalizationOptions(media.Root)));
    }

    [Fact]
    public async Task Enabled_hosted_worker_processes_completed_uploads_without_a_live_room_session()
    {
        using var media = new RecordingMediaFixture();
        var bytes = await media.GenerateAsync();
        await using var s = await OfficeScenario.CreateAsync();
        var id = await SeedCompletedRecordingAsync(s, media.Root, bytes);
        await using var factory = s.Factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AppointmentVideo:Enabled"] = "true", ["AppointmentVideo:LocalTesting"] = "true",
                ["Realtime:PublicOrigin"] = "http://localhost", ["Recordings:Enabled"] = "true",
                ["Recordings:FinalizationEnabled"] = "true", ["Recordings:RootPath"] = media.Root,
            }));
        });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var ready = await scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>().Set<RecordingFinalization>()
                .AsNoTracking().AnyAsync(j => j.Id == id && j.State == RecordingFinalizationState.Ready, timeout.Token);
            if (ready) break;
            await Task.Delay(100, timeout.Token);
        }
        Assert.Equal(1, (await ReadFinalizationAsync(s, id)).Attempts);
    }

    [Theory]
    [InlineData("office")]
    [InlineData("client")]
    public async Task Database_rejects_a_processing_job_with_a_different_capture_scope(string field)
    {
        using var media = new RecordingMediaFixture();
        await using var s = await OfficeScenario.CreateAsync();
        var id = await SeedCompletedRecordingAsync(s, media.Root, WebMTestBytes);
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var source = await db.Set<AppointmentRecordingCapture>().SingleAsync(c => c.Id == id);
        var job = new RecordingFinalization(source, s.Factory.Clock.UtcNow);
        db.Add(job);
        if (field == "office") db.Entry(job).Property(j => j.OfficeId).CurrentValue = Guid.NewGuid();
        else db.Entry(job).Property(j => j.ClientId).CurrentValue = Guid.NewGuid();
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Finalization_migration_can_be_reversed_and_reapplied_without_losing_uploads()
    {
        using var media = new RecordingMediaFixture();
        await using var s = await OfficeScenario.CreateAsync();
        var id = await SeedCompletedRecordingAsync(s, media.Root, WebMTestBytes);
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var migrator = db.GetService<IMigrator>();
        var source = await db.Set<AppointmentRecordingCapture>().SingleAsync(c => c.Id == id);
        var pending = new RecordingFinalization(source, s.Factory.Clock.UtcNow);
        db.Add(pending); await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
        try
        {
            await migrator.MigrateAsync("AddRecordingCaptures");
            Assert.True(await db.Set<AppointmentRecordingCapture>().AsNoTracking().AnyAsync(c => c.Id == id));
            Assert.Single(await db.Set<AppointmentRecordingChunk>().AsNoTracking().Where(c => c.CaptureId == id).ToArrayAsync());
            await migrator.MigrateAsync();
            Assert.Equal(applied, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
            Assert.Empty(await db.Set<RecordingFinalization>().AsNoTracking().ToArrayAsync());
        }
        finally { await migrator.MigrateAsync(); }
        Assert.True(await ProcessRecordingAsync(s, FinalizationOptions(media.Root)));
        Assert.Equal(RecordingFinalizationState.Failed, (await ReadFinalizationAsync(s, id)).State);
    }

    private sealed class WaitingRecordingValidator(IRecordingMediaValidator inner) : IRecordingMediaValidator
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<RecordingMediaInspection> ValidateAsync(string path, long maximumDurationMilliseconds, CancellationToken ct)
        {
            Entered.TrySetResult();
            await Release.Task.WaitAsync(ct);
            return await inner.ValidateAsync(path, maximumDurationMilliseconds, ct);
        }
    }

    private sealed class RejectUnexpectedRecordingValidation : IRecordingMediaValidator
    {
        public bool Called { get; private set; }
        public Task<RecordingMediaInspection> ValidateAsync(string path, long maximumDurationMilliseconds, CancellationToken ct)
        { Called = true; throw new InvalidOperationException("Validation was not expected while quota is exhausted."); }
    }

    private sealed class TimedOutRecordingValidator : IRecordingMediaValidator
    {
        public Task<RecordingMediaInspection> ValidateAsync(string path, long maximumDurationMilliseconds, CancellationToken ct) =>
            Task.FromException<RecordingMediaInspection>(new TimeoutException("Simulated media deadline."));
    }

    private sealed class MutatingRecordingValidator : IRecordingMediaValidator
    {
        public async Task<RecordingMediaInspection> ValidateAsync(string path, long maximumDurationMilliseconds, CancellationToken ct)
        {
            await using var file = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None);
            await file.WriteAsync(new byte[] { 0 }, ct);
            return new(1200, 14, 61, new string('c', 64));
        }
    }
}
