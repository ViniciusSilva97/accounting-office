using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Clients;
using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence;
using AccountingOffice.Infrastructure.Recordings;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class RecordingRestoreFactAttribute : FactAttribute
{
    public RecordingRestoreFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TEST_RECORDING_RESTORE_DRIVER")))
            Skip = "Requer harness descartável de recuperação: tests/recording-restore-smoke.sh (Docker) ou driver nativo explícito; execução dirigida obrigatória.";
    }
}

public sealed partial class OfficeTeamFlowTests
{
    private sealed record RecordingRestoreProbe(Guid Available, Guid Removed, Guid Pending, Guid Revoked,
        Guid Waiting, Guid Contact, Guid OtherContact, DateTimeOffset Now, byte[] Bytes, int Grants, int Activities, FiscalSlaRestoreProbe Sla);

    [RecordingRestoreFact]
    public async Task Recording_backup_restores_media_permissions_removals_and_quota()
    {
        var sourceConnection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("TEST_DATABASE_CONNECTION"));
        var bundle = Environment.GetEnvironmentVariable("TEST_RECORDING_RESTORE_BUNDLE")!;
        var driver = Environment.GetEnvironmentVariable("TEST_RECORDING_RESTORE_DRIVER")!;
        // Scenario setup resets its database. Refuse a normal installation before creating the fixture.
        Assert.Equal("recording_restore_test", sourceConnection.Database);
        Assert.Equal("recording_restore_test", sourceConnection.Username);
        Assert.StartsWith("recording-restore-source-", Environment.GetEnvironmentVariable("TEST_RECORDING_RESTORE_SOURCE"));
        Assert.True(Path.IsPathFullyQualified(bundle) && Directory.Exists(bundle));
        Assert.True(Path.IsPathFullyQualified(driver) && File.Exists(driver));
        var sourceRoot = Path.Combine(bundle, "source-media"); Directory.CreateDirectory(sourceRoot);
        var probe = await SeedRecordingRestoreAsync(sourceRoot); // Disposes the source app and all scopes before the backup.
        var info = new ProcessStartInfo("bash") { WorkingDirectory = RestoreRepositoryRoot(), UseShellExecute = false };
        info.ArgumentList.Add(driver);
        using (var process = Process.Start(info)!)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch { if (!process.HasExited) process.Kill(entireProcessTree: true); throw; }
            Assert.Equal(0, process.ExitCode);
        }
        var targetConnection = await File.ReadAllTextAsync(Path.Combine(bundle, "target-connection"));
        var target = new NpgsqlConnectionStringBuilder(targetConnection);
        Assert.Equal("recording_restore_test", target.Username);
        Assert.StartsWith("recording_restore_test", target.Database);
        Assert.True(target.Port != sourceConnection.Port || target.Database != sourceConnection.Database);
        var root = Path.Combine(bundle, "target-media");
        await using var parent = new AccountingOfficeApiFactory(databaseConnection: targetConnection); parent.Clock.FixedNow = probe.Now;
        await using var factory = parent.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration(configuration =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:AccountingOffice"] = targetConnection,
                ["Recordings:RootPath"] = root, ["Recordings:HistoryEnabled"] = "true",
                ["Recordings:CleanupEnabled"] = "false", ["Recordings:AutomaticRetentionEnabled"] = "false",
                ["Recordings:Enabled"] = "false", ["Recordings:FinalizationEnabled"] = "false",
            })));
        using var portal = await ExistingRecordingPortalAsync(factory, probe.Contact);
        using var other = await ExistingRecordingPortalAsync(factory, probe.OtherContact);
        using var office = Browser(factory);
        Assert.Equal(HttpStatusCode.NoContent, (await Login(office, "admin@example.com", "Admin#2026")).StatusCode);
        await VerifyFiscalSlaRestoreAsync(factory, probe.Sla, office, portal);
        var list = await portal.GetStringAsync("/recordings");
        Assert.Contains(probe.Available.ToString(), list);
        foreach (var id in new[] { probe.Removed, probe.Pending, probe.Revoked })
        {
            Assert.DoesNotContain(id.ToString(), list);
            Assert.Equal(HttpStatusCode.Forbidden, (await portal.GetAsync($"/api/recordings/{id}/content")).StatusCode);
        }
        using var rangeRequest = new HttpRequestMessage(HttpMethod.Get, $"/api/recordings/{probe.Available}/content");
        rangeRequest.Headers.Range = new RangeHeaderValue(0, 63);
        using var range = await portal.SendAsync(rangeRequest);
        Assert.Equal(HttpStatusCode.PartialContent, range.StatusCode);
        Assert.Equal(probe.Bytes[..64], await range.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await portal.GetAsync($"/api/recordings/{probe.Available}/download")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync($"/api/recordings/{probe.Available}/content")).StatusCode);
        Assert.Equal(probe.Bytes, await office.GetByteArrayAsync($"/api/recordings/{probe.Available}/download"));
        foreach (var id in new[] { probe.Removed, probe.Pending })
            Assert.Equal(HttpStatusCode.Forbidden, (await office.GetAsync($"/api/recordings/{id}/download")).StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        Assert.Equal(targetConnection, db.Database.GetConnectionString());
        Assert.Equal(target.Database, db.Database.GetDbConnection().Database);
        Assert.Equal(6, await db.Set<AppointmentRecordingCapture>().CountAsync());
        Assert.Equal(4, await db.Set<RecordingFinalization>().CountAsync());
        Assert.Equal(probe.Grants, await db.Set<RecordingAccessGrant>().CountAsync());
        Assert.True(await db.Set<RecordingAccessActivity>().CountAsync() >= probe.Activities);
        Assert.Equal(2, await db.Set<AppointmentRecordingConfirmation>().CountAsync());
        var removed = await db.Set<RecordingRemoval>().AsNoTracking().SingleAsync(r => r.Id == probe.Removed);
        Assert.NotNull(removed.RemovedAt);
        Assert.Null((await db.Set<RecordingRemoval>().AsNoTracking().SingleAsync(r => r.Id == probe.Pending)).RemovedAt);
        Assert.False(Directory.Exists(Path.Combine(root, probe.Removed.ToString("N"))));
        Assert.True(Directory.Exists(Path.Combine(root, probe.Pending.ToString("N"))));
        Assert.True(File.Exists(Path.Combine(root, ".leases", probe.Removed.ToString("N") + ".removed")));
        var options = Options.Create(new RecordingCaptureOptions { RootPath = root, HistoryEnabled = true,
            CleanupEnabled = true, Enabled = true, FinalizationEnabled = true, MaximumRecordingBytes = 8388608, OfficeQuotaBytes = 8388608 });
        var storage = new RecordingFinalizationStorage(new RecordingChunkStorage(options), options);
        var finalizer = new RecordingFinalizationService(db, parent.Clock, storage, new FfmpegRecordingMediaValidator(options), options);
        Assert.True(await finalizer.ProcessNextAsync(default));
        var waiting = await db.Set<RecordingFinalization>().AsNoTracking().SingleAsync(j => j.Id == probe.Waiting);
        Assert.Equal(RecordingFinalizationFailure.Quota, waiting.Failure); Assert.Equal(0, waiting.Attempts);
        // Actual admission to finalization, not a duplicate test implementation of the quota formula.
        var retention = new RecordingRetentionService(db, parent.Clock,
            scope.ServiceProvider.GetRequiredService<IRecordingHistoryService>(), new RecordingCleanupStorage(options), options);
        Assert.True(await retention.ProcessNextAsync(default));
        Assert.False(await retention.ProcessNextAsync(default));
        Assert.NotNull((await db.Set<RecordingRemoval>().AsNoTracking().SingleAsync(r => r.Id == probe.Pending)).RemovedAt);
        parent.Clock.FixedNow = parent.Clock.UtcNow.AddSeconds(31);
        Assert.True(await finalizer.ProcessNextAsync(default));
        waiting = await db.Set<RecordingFinalization>().AsNoTracking().SingleAsync(j => j.Id == probe.Waiting);
        Assert.Equal(RecordingFinalizationState.Ready, waiting.State);
        Assert.Equal(CaptureHash(probe.Bytes), waiting.MediaHash);
        Assert.False(Directory.Exists(Path.Combine(root, probe.Pending.ToString("N"))));
        foreach (var id in new[] { probe.Removed, probe.Pending })
            await Assert.ThrowsAsync<DomainConflictException>(() => new RecordingChunkStorage(options).PutAsync(id, 0,
                CaptureHash(probe.Bytes), new MemoryStream(probe.Bytes), default));
        Assert.Equal(removed.RemovedAt, (await db.Set<RecordingRemoval>().AsNoTracking().SingleAsync(r => r.Id == probe.Removed)).RemovedAt);
        Assert.Equal(6, await db.Set<AppointmentRecordingCapture>().CountAsync());
        Assert.Equal(probe.Grants, await db.Set<RecordingAccessGrant>().CountAsync());
    }

    private static string RestoreRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AccountingOffice.slnx"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Execute no checkout do projeto de teste.");
    }

    private static async Task<RecordingRestoreProbe> SeedRecordingRestoreAsync(string root)
    {
        using var media = new RecordingMediaFixture(); var bytes = await media.GenerateAsync();
        Assert.InRange(bytes.Length, 1024, 524288);
        await using var s = await OfficeScenario.CreateAsync(databaseConnection: Environment.GetEnvironmentVariable("TEST_DATABASE_CONNECTION"));
        await using (var guard = s.Factory.Services.CreateAsyncScope())
        {
            var source = guard.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            Assert.Equal("recording_restore_test", source.Database.GetDbConnection().Database);
            Assert.Equal("recording_restore_test", await source.Database.SqlQuery<string>($"SELECT current_database() AS \"Value\"").SingleAsync());
        }
        var available = await SeedCompletedRecordingAsync(s, root, bytes);
        Assert.True(await ProcessRecordingAsync(s, FinalizationOptions(root)));
        async Task<Guid> Copy(bool finalize)
        {
            await using var scope = s.Factory.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var source = await db.Set<AppointmentRecordingCapture>().AsNoTracking().SingleAsync(c => c.Id == available);
            var consent = await db.Set<AppointmentRecordingConsent>().Include(c => c.Participants).SingleAsync(c => c.Id == source.ConsentId);
            var capture = new AppointmentRecordingCapture(Guid.NewGuid(), consent, source.RecorderUserId, "restore-fixture", "version", "[]", source.StartedAt);
            await new RecordingChunkStorage(Options.Create(FinalizationOptions(root))).PutAsync(capture.Id, 0, CaptureHash(bytes), new MemoryStream(bytes), default);
            capture.Appended(0, bytes.Length, 268435456, source.StartedAt); capture.Seal(source.StartedAt.AddSeconds(2));
            capture.Complete(1, bytes.Length, CaptureManifest(bytes), source.StartedAt.AddSeconds(3));
            db.Add(capture); db.Add(new AppointmentRecordingChunk(capture.Id, 0, bytes.Length, CaptureHash(bytes))); await db.SaveChangesAsync();
            if (finalize) Assert.True(await ProcessRecordingAsync(s, FinalizationOptions(root)));
            return capture.Id;
        }
        var removed = await Copy(true); var pending = await Copy(true); var revoked = await Copy(true); var waiting = await Copy(false);
        // An interrupted, non-playable upload makes the real 8 MiB quota boundary observable after restore.
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var source = await db.Set<AppointmentRecordingCapture>().SingleAsync(c => c.Id == available);
            var consent = await db.Set<AppointmentRecordingConsent>().Include(c => c.Participants).SingleAsync(c => c.Id == source.ConsentId);
            var capture = new AppointmentRecordingCapture(Guid.NewGuid(), consent, source.RecorderUserId, "interrupted-fixture", "version", "[]", source.StartedAt);
            var remaining = 8388608 - 2097152 - 6 * bytes.Length; var sequence = 0;
            while (remaining > 0)
            {
                var chunk = new byte[Math.Min(1048576, remaining)]; remaining -= chunk.Length;
                await new RecordingChunkStorage(Options.Create(FinalizationOptions(root))).PutAsync(capture.Id, sequence, CaptureHash(chunk), new MemoryStream(chunk), default);
                capture.Appended(sequence, chunk.Length, 8388608, source.StartedAt);
                db.Add(new AppointmentRecordingChunk(capture.Id, sequence++, chunk.Length, CaptureHash(chunk)));
            }
            capture.Interrupt(source.StartedAt.AddSeconds(1)); db.Add(capture); await db.SaveChangesAsync();
        }
        await WithRetentionAsync(s, RetentionOptions(root), async (retention, history, db) =>
        {
            var admin = await RecordingUserAsync(db, s.AdminId);
            foreach (var id in new[] { available, removed, pending, revoked }) await history.ChangeAccessAsync(admin, id, s.ContactId, true, id != available, default);
            await history.ChangeAccessAsync(admin, revoked, s.ContactId, false, false, default);
            await retention.RequestRemovalAsync(admin, removed, true, default); Assert.True(await retention.ProcessNextAsync(default));
            await retention.RequestRemovalAsync(admin, pending, true, default);
            return true;
        });
        await using var finalScope = s.Factory.Services.CreateAsyncScope(); var context = finalScope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var officeId = await context.Clients.Where(c => c.Id == s.ClientId).Select(c => c.OfficeId).SingleAsync();
        var otherClient = await context.Clients.Where(c => c.Id != s.ClientId && c.OfficeId == officeId).FirstAsync();
        var contact = await finalScope.ServiceProvider.GetRequiredService<AddClientContactHandler>().HandleAsync(
            new(s.AdminId, otherClient.Id, "Outro contato de restauração", "restore-other@example.com", null, ClientContactRole.Finance), default);
        var otherContact = contact.Contacts.Single().Id;
        var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = "restore-other@example.com", Email = "restore-other@example.com",
            EmailConfirmed = true, OfficeId = otherClient.OfficeId, ClientId = otherClient.Id, ClientContactId = otherContact,
            UserKind = ApplicationUserKind.ClientContact, PortalAccessEnabled = true };
        Assert.True((await finalScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().CreateAsync(user)).Succeeded);
        var appointment = await context.Set<AppointmentRecordingCapture>().Where(c => c.Id == available).Select(c => c.AppointmentId).SingleAsync();
        await finalScope.ServiceProvider.GetRequiredService<IAppointmentReceptionService>().FinishAsync(s.MemberId, appointment, default);
        var sla = await SeedFiscalSlaRestoreAsync(s);
        return new(available, removed, pending, revoked, waiting, s.ContactId, otherContact,
            s.Factory.Clock.UtcNow.AddHours(1), bytes, await context.Set<RecordingAccessGrant>().CountAsync(), await context.Set<RecordingAccessActivity>().CountAsync(), sla);
    }
}
