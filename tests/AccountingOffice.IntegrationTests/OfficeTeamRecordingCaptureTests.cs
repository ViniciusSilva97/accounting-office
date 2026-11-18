using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence;
using AccountingOffice.Infrastructure.Recordings;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    private sealed class CapturePresence : IRecordingPresence
    {
        public RecordingPresence Value { get; set; } = new("", []);
        public Task<RecordingPresence> ReadAsync(Guid appointmentId, bool requireLiveAuthorization, CancellationToken ct) => Task.FromResult(Value);
    }
    private static readonly byte[] WebMTestBytes = [0x1a, 0x45, 0xdf, 0xa3, 0x01, 0x02, 0x03, 0x04]; // Header-only fixture; never claimed playable.
    private static string CaptureHash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static string CaptureManifest(params byte[][] chunks) => CaptureHash(Encoding.UTF8.GetBytes(string.Concat(chunks.Select((b, i) => $"{i}:{b.Length}:{CaptureHash(b)}\n"))));

    [Fact]
    public async Task Recording_upload_keeps_last_chunk_idempotent_receipts_and_stages_only_after_sealing()
    {
        await using var s = await OfficeScenario.CreateAsync(); var room = await AdmittedRoomAsync(s);
        using var portal = await AppointmentPortalBrowserAsync(s.Factory, s.ClientId, s.ContactId);
        var consent = Guid.NewGuid(); var user = Guid.Empty; var primaryUser = Guid.Empty;
        await WithConsentsAsync(s, service => service.RequestConsentAsync(s.MemberId, room.Id, consent, default));
        await WithConsentsAsync(s, service => service.ConfirmConsentOfficeAsync(s.MemberId, room.Id, consent, AppointmentRecordingConsent.CurrentPolicyVersion, default));
        await WithConsentsAsync(s, service => service.ConfirmConsentPortalAsync(s.ClientId, s.ContactId, room.Id, consent, AppointmentRecordingConsent.CurrentPolicyVersion, default));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            user = await db.Users.Where(u => u.TeamMemberId == s.MemberId).Select(u => u.Id).SingleAsync();
            primaryUser = await db.Users.Where(u => u.ClientContactId == s.ContactId).Select(u => u.Id).SingleAsync();
        }
        var presence = new CapturePresence { Value = new("revision-1", [new("office", user, s.MemberId, false, DateTimeOffset.UtcNow.AddHours(1)),
            new("portal", primaryUser, s.ContactId, true, DateTimeOffset.UtcNow.AddHours(1))]) };
        var directory = Path.Combine(Path.GetTempPath(), "recording-test-" + Guid.NewGuid().ToString("N"));
        await using var factory = s.Factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AppointmentVideo:Enabled"] = "true", ["AppointmentVideo:LocalTesting"] = "true", ["AppointmentVideo:GroupEnabled"] = "true",
                ["Realtime:PublicOrigin"] = "https://192.168.3.4:8443", ["Recordings:Enabled"] = "true", ["Recordings:RootPath"] = directory,
            }));
            builder.ConfigureTestServices(services => services.AddSingleton<IRecordingPresence>(presence));
        });
        foreach (var worker in factory.Services.GetServices<IHostedService>().OfType<RecordingCaptureWorker>()) await worker.StopAsync(default);
        async Task Run(Func<IAppointmentRecordingCaptureService, Task> action)
        {
            await using var scope = factory.Services.CreateAsyncScope(); await action(scope.ServiceProvider.GetRequiredService<IAppointmentRecordingCaptureService>());
        }
        try
        {
            var id = Guid.NewGuid();
            await Run(service => service.StartAsync(user, room.Id, id, consent, "office", default));
            await Run(service => service.StartAsync(user, room.Id, id, consent, "office", default));
            await Assert.ThrowsAsync<DomainConflictException>(() => Run(service => service.StartAsync(user, room.Id, Guid.NewGuid(), consent, "office", default)));
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => Run(service => service.AppendAsync(primaryUser, id, 0, CaptureHash(WebMTestBytes), new MemoryStream(WebMTestBytes), default)));
            await Assert.ThrowsAsync<DomainValidationException>(() => Run(service => service.AppendAsync(user, id, 1, CaptureHash(WebMTestBytes), new MemoryStream(WebMTestBytes), default)));
            await Assert.ThrowsAsync<DomainValidationException>(() => Run(service => service.AppendAsync(user, id, 0, new string('a', 64), new MemoryStream(WebMTestBytes), default)));
            await Run(service => service.AppendAsync(user, id, 0, CaptureHash(WebMTestBytes), new MemoryStream(WebMTestBytes), default));
            await Run(service => service.AppendAsync(user, id, 0, CaptureHash(WebMTestBytes), new MemoryStream(WebMTestBytes), default));
            await Assert.ThrowsAsync<DomainConflictException>(() => Run(service => service.AppendAsync(user, id, 0, CaptureHash([1]), new MemoryStream([1]), default)));
            await Assert.ThrowsAsync<DomainConflictException>(() => Run(service => service.CompleteAsync(user, id, 1, WebMTestBytes.Length, CaptureManifest(WebMTestBytes), default)));
            await Run(service => service.SealAsync(user, id, default));
            var last = new byte[] { 5, 6, 7 };
            await Run(service => service.AppendAsync(user, id, 1, CaptureHash(last), new MemoryStream(last), default));
            await Assert.ThrowsAsync<DomainConflictException>(() => Run(service => service.CompleteAsync(user, id, 1, WebMTestBytes.Length, CaptureManifest(WebMTestBytes), default)));
            await Run(service => service.CompleteAsync(user, id, 2, WebMTestBytes.Length + last.Length, CaptureManifest(WebMTestBytes, last), default));
            await Run(service => service.CompleteAsync(user, id, 2, WebMTestBytes.Length + last.Length, CaptureManifest(WebMTestBytes, last), default));
            await using var check = factory.Services.CreateAsyncScope(); var db = check.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var saved = await db.Set<AppointmentRecordingCapture>().AsNoTracking().SingleAsync(c => c.Id == id);
            Assert.Equal(RecordingCaptureState.AwaitingValidation, saved.State); Assert.Equal(2, saved.Chunks); Assert.NotNull(saved.CompletedAt);
            Assert.Equal(2, Directory.GetFiles(directory, "*.chunk", SearchOption.AllDirectories).Length);
            Assert.DoesNotContain(Directory.GetFiles(directory, "*", SearchOption.AllDirectories), p => p.EndsWith(".partial"));
            var receipt = await db.Set<AppointmentRecordingChunk>().FirstAsync(c => c.CaptureId == id);
            db.Entry(receipt).Property(c => c.Hash).CurrentValue = new string('b', 64);
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Theory]
    [InlineData("presence")]
    [InlineData("consent")]
    [InlineData("stamp")]
    [InlineData("lease")]
    public async Task Recording_revocation_and_restart_fail_closed_without_publishing_partial_media(string reason)
    {
        await using var s = await OfficeScenario.CreateAsync(); var room = await AdmittedRoomAsync(s);
        using var portal = await AppointmentPortalBrowserAsync(s.Factory, s.ClientId, s.ContactId);
        var consent = Guid.NewGuid();
        await WithConsentsAsync(s, service => service.RequestConsentAsync(s.MemberId, room.Id, consent, default));
        await WithConsentsAsync(s, service => service.ConfirmConsentOfficeAsync(s.MemberId, room.Id, consent, AppointmentRecordingConsent.CurrentPolicyVersion, default));
        await WithConsentsAsync(s, service => service.ConfirmConsentPortalAsync(s.ClientId, s.ContactId, room.Id, consent, AppointmentRecordingConsent.CurrentPolicyVersion, default));
        Guid user, clientUser;
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            user = await db.Users.Where(u => u.TeamMemberId == s.MemberId).Select(u => u.Id).SingleAsync();
            clientUser = await db.Users.Where(u => u.ClientContactId == s.ContactId).Select(u => u.Id).SingleAsync();
        }
        var presence = new CapturePresence { Value = new("original", [new("office", user, s.MemberId, false, DateTimeOffset.UtcNow.AddHours(1)), new("portal", clientUser, s.ContactId, true, DateTimeOffset.UtcNow.AddHours(1))]) };
        await using var factory = s.Factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            { ["AppointmentVideo:Enabled"] = "true", ["AppointmentVideo:LocalTesting"] = "true", ["Realtime:PublicOrigin"] = "http://localhost", ["Recordings:Enabled"] = "true" }));
            builder.ConfigureTestServices(services => services.AddSingleton<IRecordingPresence>(presence));
        });
        foreach (var worker in factory.Services.GetServices<IHostedService>().OfType<RecordingCaptureWorker>()) await worker.StopAsync(default);
        async Task Run(Func<IAppointmentRecordingCaptureService, Task> action)
        { await using var scope = factory.Services.CreateAsyncScope(); await action(scope.ServiceProvider.GetRequiredService<IAppointmentRecordingCaptureService>()); }
        var id = Guid.NewGuid(); await Run(service => service.StartAsync(user, room.Id, id, consent, "office", default));
        if (reason == "presence") presence.Value = new("", []); // New process has no live registry, even though the DB lease survived.
        if (reason == "lease") s.Factory.Clock.FixedNow = room.Start.AddSeconds(11);
        if (reason == "consent") await WithConsentsAsync(s, service => service.WithdrawConsentPortalAsync(s.ClientId, s.ContactId, room.Id, consent, default));
        if (reason == "stamp")
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<ApplicationUser>>();
            await users.UpdateSecurityStampAsync((await users.FindByIdAsync(clientUser.ToString()))!);
        }
        await Run(service => service.RevalidateAsync(default));
        await using var check = factory.Services.CreateAsyncScope(); var saved = await check.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>()
            .Set<AppointmentRecordingCapture>().AsNoTracking().SingleAsync(c => c.Id == id);
        Assert.Equal(RecordingCaptureState.Interrupted, saved.State); Assert.Null(saved.CompletedAt); Assert.Equal(0, saved.Chunks);
    }

    [Fact]
    public async Task Sealed_recording_accepts_only_its_last_blocks_for_twenty_seconds_after_finish()
    {
        await using var s = await OfficeScenario.CreateAsync(); var room = await AdmittedRoomAsync(s);
        using var portal = await AppointmentPortalBrowserAsync(s.Factory, s.ClientId, s.ContactId);
        var consent = Guid.NewGuid();
        await WithConsentsAsync(s, service => service.RequestConsentAsync(s.MemberId, room.Id, consent, default));
        await WithConsentsAsync(s, service => service.ConfirmConsentOfficeAsync(s.MemberId, room.Id, consent, AppointmentRecordingConsent.CurrentPolicyVersion, default));
        await WithConsentsAsync(s, service => service.ConfirmConsentPortalAsync(s.ClientId, s.ContactId, room.Id, consent, AppointmentRecordingConsent.CurrentPolicyVersion, default));
        Guid user, clientUser;
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        { var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>(); user = await db.Users.Where(u => u.TeamMemberId == s.MemberId).Select(u => u.Id).SingleAsync(); clientUser = await db.Users.Where(u => u.ClientContactId == s.ContactId).Select(u => u.Id).SingleAsync(); }
        var presence = new CapturePresence { Value = new("before", [new("office", user, s.MemberId, false, DateTimeOffset.UtcNow.AddHours(1)), new("portal", clientUser, s.ContactId, true, DateTimeOffset.UtcNow.AddHours(1))]) };
        var directory = Path.Combine(Path.GetTempPath(), "recording-close-" + Guid.NewGuid().ToString("N"));
        await using var factory = s.Factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development"); builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            { ["AppointmentVideo:Enabled"] = "true", ["AppointmentVideo:LocalTesting"] = "true", ["Realtime:PublicOrigin"] = "http://localhost", ["Recordings:Enabled"] = "true", ["Recordings:RootPath"] = directory }));
            builder.ConfigureTestServices(services => services.AddSingleton<IRecordingPresence>(presence));
        });
        foreach (var worker in factory.Services.GetServices<IHostedService>().OfType<RecordingCaptureWorker>()) await worker.StopAsync(default);
        async Task Run(Func<IAppointmentRecordingCaptureService, Task> action)
        { await using var scope = factory.Services.CreateAsyncScope(); await action(scope.ServiceProvider.GetRequiredService<IAppointmentRecordingCaptureService>()); }
        try
        {
            var id = Guid.NewGuid(); await Run(service => service.StartAsync(user, room.Id, id, consent, "office", default));
            await Run(service => service.SealAsync(user, id, default));
            s.Factory.Clock.FixedNow = room.Start.AddSeconds(5);
            await using (var scope = s.Factory.Services.CreateAsyncScope()) await scope.ServiceProvider.GetRequiredService<IAppointmentReceptionService>().FinishAsync(s.MemberId, room.Id, default);
            presence.Value = new("", []);
            await Run(service => service.AppendAsync(user, id, 0, CaptureHash(WebMTestBytes), new MemoryStream(WebMTestBytes), default));
            await Run(service => service.CompleteAsync(user, id, 1, WebMTestBytes.Length, CaptureManifest(WebMTestBytes), default));
            // Complete receipts do not reopen capture, and append still requires an open upload window/state.
            await Assert.ThrowsAsync<DomainConflictException>(() => Run(service => service.AppendAsync(user, id, 1, CaptureHash([1]), new MemoryStream([1]), default)));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task Recording_http_adapter_checks_csrf_and_owner_before_accepting_any_media()
    {
        await using var s = await OfficeScenario.CreateAsync(); var room = await AdmittedRoomAsync(s);
        using var portal = await AppointmentPortalBrowserAsync(s.Factory, s.ClientId, s.ContactId);
        var input = new { appointmentId = room.Id, operationId = Guid.NewGuid(), consentId = Guid.NewGuid(), connectionId = "fake" };
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Colleague.PostAsJsonAsync("/api/video/recordings/start", input)).StatusCode);
        var csrf = ExtractAntiforgeryToken(await portal.GetStringAsync($"/appointments/{room.Id}/room"));
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/video/recordings/start") { Content = JsonContent.Create(input) };
        request.Headers.Add("RequestVerificationToken", csrf);
        Assert.Equal(HttpStatusCode.Forbidden, (await portal.SendAsync(request)).StatusCode);
        using var origin = new HttpRequestMessage(HttpMethod.Get, $"/api/video/recordings/status/{room.Id}"); origin.Headers.Add("Origin", "https://foreign.example");
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Colleague.SendAsync(origin)).StatusCode);
    }
    [Fact]
    public async Task Recording_real_registry_http_streaming_rechecks_membership_even_for_duplicate_receipts()
    {
        await using var s = await OfficeScenario.CreateAsync(); var room = await AdmittedRoomAsync(s);
        using var portal = await AppointmentPortalBrowserAsync(s.Factory, s.ClientId, s.ContactId);
        var actors = await VideoActorsAsync(s); var consent = Guid.NewGuid();
        await WithConsentsAsync(s, service => service.RequestConsentAsync(s.MemberId, room.Id, consent, default));
        await WithConsentsAsync(s, service => service.ConfirmConsentOfficeAsync(s.MemberId, room.Id, consent, AppointmentRecordingConsent.CurrentPolicyVersion, default));
        await WithConsentsAsync(s, service => service.ConfirmConsentPortalAsync(s.ClientId, s.ContactId, room.Id, consent, AppointmentRecordingConsent.CurrentPolicyVersion, default));
        var directory = Path.Combine(Path.GetTempPath(), "recording-http-" + Guid.NewGuid().ToString("N"));
        await using var factory = s.Factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development"); builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            { ["AppointmentVideo:Enabled"] = "true", ["AppointmentVideo:LocalTesting"] = "true", ["AppointmentVideo:GroupEnabled"] = "true",
                ["Realtime:PublicOrigin"] = "https://192.168.3.4:8443", ["Recordings:Enabled"] = "true", ["Recordings:RootPath"] = directory }));
        });
        foreach (var worker in factory.Services.GetServices<IHostedService>().OfType<RecordingCaptureWorker>()) await worker.StopAsync(default);
        async Task Join(string id, System.Security.Claims.ClaimsPrincipal principal)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<AccountingOffice.Api.Video.VideoSessionCoordinator>()
                .JoinAsync(principal, id, room.Id, DateTimeOffset.UtcNow.AddHours(1), default, 2);
        }
        await Join("office", actors.Office); await Join("portal", actors.Portal);
        using var browser = Browser(factory); browser.BaseAddress = new Uri("https://192.168.3.4:8443");
        Assert.Equal(HttpStatusCode.NoContent, (await Login(browser, "colega@example.com", "Colleague#2026")).StatusCode);
        var csrf = ExtractAntiforgeryToken(await browser.GetStringAsync($"/appointments/{room.Id}/room"));
        async Task<HttpResponseMessage> Send(string path, HttpContent? content)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/video/recordings/" + path) { Content = content };
            request.Headers.Add("RequestVerificationToken", csrf);
            if (path.Contains("/chunks/")) request.Headers.Add("X-Chunk-SHA256", CaptureHash(WebMTestBytes));
            return await browser.SendAsync(request);
        }
        try
        {
            var id = Guid.NewGuid();
            Assert.Equal(HttpStatusCode.OK, (await Send("start", JsonContent.Create(new { appointmentId = room.Id, operationId = id, consentId = consent, connectionId = "office" }))).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await Send($"{id}/chunks/0", new ByteArrayContent(WebMTestBytes))).StatusCode);
            var registry = factory.Services.GetRequiredService<AccountingOffice.Api.Video.VideoRoomRegistry>();
            var previousVersion = registry.RecordingVersion(room.Id);
            registry.Remove("portal"); await Join("portal-again", actors.Portal);
            Assert.NotEqual(previousVersion, registry.RecordingVersion(room.Id));
            Assert.Equal(HttpStatusCode.Forbidden, (await Send($"{id}/chunks/0", new ByteArrayContent(WebMTestBytes))).StatusCode);
            await using var check = factory.Services.CreateAsyncScope();
            var row = await check.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>().Set<AppointmentRecordingCapture>().AsNoTracking().SingleAsync(r => r.Id == id);
            Assert.Equal(RecordingCaptureState.Interrupted, row.State); Assert.Equal(1, row.Chunks); Assert.Null(row.CompletedAt);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task Recording_storage_bounds_streams_and_failed_streams_leave_no_published_receipts()
    {
        var root = Path.Combine(Path.GetTempPath(), "recording-storage-" + Guid.NewGuid().ToString("N"));
        var storage = new RecordingChunkStorage(Microsoft.Extensions.Options.Options.Create(new RecordingCaptureOptions { RootPath = root }));
        try
        {
            var large = new byte[RecordingCaptureOptions.MaximumChunkBytes + 1]; var id = Guid.NewGuid();
            await Assert.ThrowsAsync<DomainValidationException>(() => storage.PutAsync(id, 0, CaptureHash(large), new MemoryStream(large), default));
            // The permanent coordination inode is metadata, never a published chunk or temporary upload.
            Assert.Equal(Path.Combine(root, ".leases", $"{id:N}.lock"), Assert.Single(Directory.GetFiles(root, "*", SearchOption.AllDirectories)));
            await Assert.ThrowsAsync<IOException>(() => storage.PutAsync(id, 0, CaptureHash(WebMTestBytes), new BrokenRecordingStream(), default));
            Assert.Equal(Path.Combine(root, ".leases", $"{id:N}.lock"), Assert.Single(Directory.GetFiles(root, "*", SearchOption.AllDirectories)));
            Assert.Throws<DomainValidationException>(() => storage.PathFor(id, -1, "../escape"));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
    private sealed class BrokenRecordingStream : MemoryStream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromException<int>(new IOException("Simulated failed stream."));
    }

    [Fact]
    public async Task Disabling_local_video_also_disables_recording_without_breaking_startup()
    {
        await using var s = await OfficeScenario.CreateAsync();
        await using var factory = s.Factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            { ["AppointmentVideo:Enabled"] = "false", ["AppointmentVideo:LocalTesting"] = "true",
                ["Realtime:PublicOrigin"] = "https://192.168.3.4:8443", ["Recordings:Enabled"] = "true" }));
        });
        Assert.False(factory.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<RecordingCaptureOptions>>().Value.Enabled);
    }

}
