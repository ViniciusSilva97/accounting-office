using System.Collections.Concurrent;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using AccountingOffice.Api.Video;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure.Appointments;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    private const string TestTurnSecret = "temporary-test-secret-with-at-least-32-characters";
    private static WebRtcMediaAdapter TestVideoAdapter(bool enabled = true) => new(Options.Create(new AppointmentVideoOptions
    { Enabled = enabled, TurnUrls = ["turn:relay.example:3478?transport=udp"], TurnSharedSecret = TestTurnSecret }));

    [Fact]
    public async Task Video_signaling_requires_designated_participants_and_issues_only_temporary_relay_credentials()
    {
        await using var s = await OfficeScenario.CreateAsync();
        var room = await AdmittedRoomAsync(s);
        using var browser = await AppointmentPortalBrowserAsync(s.Factory, s.ClientId, s.ContactId);
        var actors = await VideoActorsAsync(s);
        var registry = new VideoRoomRegistry(); var captured = new CapturedVideoHub();
        async Task Run(Func<VideoSessionCoordinator, Task> action)
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            await action(new(registry, scope.ServiceProvider.GetRequiredService<VideoAuthorization>(), TestVideoAdapter(), captured));
        }
        VideoJoinResult? office = null, portal = null;
        await Run(async video => office = await video.JoinAsync(actors.Office, "office", room.Id, DateTimeOffset.UtcNow.AddHours(1), default));
        await Run(async video => portal = await video.JoinAsync(actors.Portal, "portal", room.Id, DateTimeOffset.UtcNow.AddHours(1), default));
        Assert.NotNull(office); Assert.NotNull(portal);
        Assert.False(office.Polite); Assert.True(portal.Polite); Assert.Equal("office", portal.PeerId);
        Assert.Equal("relay", portal.Media.IceTransportPolicy); Assert.Equal(room.Start.AddMinutes(30), portal.Media.ExpiresAt);
        var ice = Assert.Single(portal.Media.IceServers);
        Assert.StartsWith(room.Start.AddMinutes(30).ToUnixTimeSeconds() + ":", ice.Username);
        Assert.DoesNotContain(s.ClientId.ToString(), ice.Username);
        Assert.Equal(Convert.ToBase64String(HMACSHA1.HashData(Encoding.UTF8.GetBytes(TestTurnSecret), Encoding.UTF8.GetBytes(ice.Username))), ice.Credential);
        Assert.NotEqual(TestTurnSecret, ice.Credential);
        Assert.Contains(captured.Events, item => item.Target == "office" && item.Kind == "joined" && item.Peer == "portal");
        await Run(async video => Assert.Equal("portal", (await video.JoinAsync(actors.Portal, "portal", room.Id, DateTimeOffset.UtcNow.AddHours(1), default)).ConnectionId));
        await Assert.ThrowsAsync<DomainConflictException>(() => Run(video => video.JoinAsync(actors.Portal, "other-tab", room.Id, DateTimeOffset.UtcNow.AddHours(1), default)));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Run(video => video.JoinAsync(actors.Admin, "admin", room.Id, DateTimeOffset.UtcNow.AddHours(1), default)));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Run(video => video.JoinAsync(actors.Portal, "expired", room.Id, DateTimeOffset.UtcNow.AddSeconds(-1), default)));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Run(video => video.SignalAsync("unknown", "portal", new("offer", "v=0\noffer"), default)));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Run(video => video.SignalAsync("office", "foreign", new("offer", "v=0\noffer"), default)));
        foreach (var signal in new[] { new VideoSignal("unknown", "data"), new("offer", ""), new("offer", new string('x', 48001)),
            new("ice", "invalid json"), new("ice", "[]"), new("ice", "{}"), new("ice", "{\"candidate\":false}"),
            new("ice", "{\"candidate\":\"" + new string('x', 2049) + "\"}") })
            await Assert.ThrowsAsync<DomainValidationException>(() => Run(video => video.SignalAsync("office", "portal", signal, default)));
        var offer = new VideoSignal("offer", "v=0\nfictitious-offer");
        await Run(video => video.SignalAsync("office", "portal", offer, default));
        await Run(video => video.SignalAsync("portal", "office", new("answer", "v=0\nfictitious-answer"), default));
        await Run(video => video.SignalAsync("portal", "office", new("ice", "{\"candidate\":\"candidate:fictitious\"}"), default));
        Assert.Contains(captured.Events, item => item.Target == "portal" && item.Signal == new VideoSignalEnvelope("office", offer));
        await Run(video => video.HeartbeatAsync("portal", default));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IAppointmentReceptionService>().FinishAsync(s.MemberId, room.Id, default);
        await Run(video => video.RevalidateAsync(default));
        Assert.Empty(registry.Snapshot());
        Assert.Equal(2, captured.Events.Count(item => item.Kind == "closed"));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Run(video => video.JoinAsync(actors.Portal, "again", room.Id, DateTimeOffset.UtcNow.AddHours(1), default)));
        await Run(video => video.LeaveAsync("portal"));
        await Run(video => video.CloseAllAsync());
    }

    [Fact]
    public async Task Active_video_sessions_are_removed_after_stamp_contact_portal_access_assignment_and_time_revocation()
    {
        await using var s = await OfficeScenario.CreateAsync();
        var room = await AdmittedRoomAsync(s);
        using var browser = await AppointmentPortalBrowserAsync(s.Factory, s.ClientId, s.ContactId);
        var actors = await VideoActorsAsync(s);
        var registry = new VideoRoomRegistry(); var captured = new CapturedVideoHub();
        async Task Run(Func<VideoSessionCoordinator, Task> action)
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            await action(new(registry, scope.ServiceProvider.GetRequiredService<VideoAuthorization>(), TestVideoAdapter(), captured));
        }
        async Task Join()
        {
            await Run(video => video.JoinAsync(actors.Office, "office", room.Id, DateTimeOffset.UtcNow.AddHours(1), default));
            await Run(video => video.JoinAsync(actors.Portal, "portal", room.Id, DateTimeOffset.UtcNow.AddHours(1), default));
        }
        await Join();
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await users.UpdateSecurityStampAsync((await users.FindByEmailAsync("appointments-client@example.com"))!);
        }
        await Run(video => video.RevalidateAsync(default));
        Assert.Single(registry.Snapshot());
        Assert.Equal("office", registry.Snapshot()[0].ConnectionId);
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Run(video => video.HeartbeatAsync("portal", default)));
        await Run(video => video.LeaveAsync("office"));
        actors = await VideoActorsAsync(s); await Join();
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            db.Entry(await db.ClientContacts.SingleAsync(row => row.Id == s.ContactId)).Property(row => row.IsActive).CurrentValue = false;
            await db.SaveChangesAsync();
        }
        await Run(video => video.RevalidateAsync(default)); Assert.Empty(registry.Snapshot());
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            db.Entry(await db.ClientContacts.SingleAsync(row => row.Id == s.ContactId)).Property(row => row.IsActive).CurrentValue = true;
            await db.SaveChangesAsync();
        }
        await Join();
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await users.FindByEmailAsync("appointments-client@example.com"))!;
            user.PortalAccessEnabled = false; await users.UpdateAsync(user);
        }
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Run(video => video.SignalAsync("office", "portal", new("offer", "v=0\nnot-forwarded"), default)));
        Assert.DoesNotContain(captured.Events, item => item.Signal?.Signal.Data.Contains("not-forwarded") == true);
        await Run(video => video.LeaveAsync("office"));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await users.FindByEmailAsync("appointments-client@example.com"))!;
            user.PortalAccessEnabled = true; await users.UpdateAsync(user);
        }
        actors = await VideoActorsAsync(s); await Join();
        await using (var scope = s.Factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IOfficeTeamAdministration>().RevokeAsync(s.AdminId, s.MemberId, s.ClientId, default);
        await Run(video => video.RevalidateAsync(default)); Assert.Empty(registry.Snapshot());
        await using (var scope = s.Factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IOfficeTeamAdministration>().AssignAsync(s.AdminId, s.MemberId, s.ClientId, default);
        // Changing portfolio access invalidates the office session; reentry needs a fresh principal.
        actors = await VideoActorsAsync(s);
        await Join(); s.Factory.Clock.FixedNow = room.Start.AddMinutes(30);
        await Run(video => video.RevalidateAsync(default)); Assert.Empty(registry.Snapshot());
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Run(video => video.JoinAsync(actors.Office, "late", room.Id, DateTimeOffset.UtcNow.AddHours(1), default)));
    }

    [Fact]
    public void Video_registry_bounds_slots_rate_and_cross_room_signaling_without_storing_signal_payloads()
    {
        var registry = new VideoRoomRegistry(); var appointmentId = Guid.NewGuid(); var principal = new ClaimsPrincipal();
        VideoPeer Peer(string id, Guid roomId, bool portal) => new(id, roomId, Guid.NewGuid(), portal, principal, DateTimeOffset.UtcNow.AddHours(1));
        var office = Peer("office", appointmentId, false); var portal = Peer("portal", appointmentId, true);
        registry.Join(office); registry.Join(portal);
        Assert.Throws<DomainAuthorizationException>(() => registry.Join(office with { AppointmentId = Guid.NewGuid() }));
        registry.Join(Peer("foreign", Guid.NewGuid(), true));
        Assert.Throws<DomainAuthorizationException>(() => registry.Pair("office", "foreign"));
        Assert.Throws<DomainAuthorizationException>(() => registry.Pair("office", "office"));
        for (var i = 0; i < 240; i++) Assert.Equal(portal, registry.Pair("office", "portal").Receiver);
        Assert.Throws<DomainValidationException>(() => registry.Pair("office", "portal"));
        Assert.True(registry.Contains(office)); Assert.Equal(portal, registry.Remove("office").Other);
        Assert.False(registry.Contains(office)); Assert.Null(registry.Remove("office").Removed);
        while (registry.Snapshot().Length < 64) registry.Join(Peer(Guid.NewGuid().ToString(), Guid.NewGuid(), false));
        Assert.Throws<DomainConflictException>(() => registry.Join(Peer("overflow", Guid.NewGuid(), false)));
    }

    [Fact]
    public void Video_configuration_defaults_off_and_rejects_incomplete_or_unsafe_relay_configuration()
    {
        Assert.True(new AppointmentVideoOptions().IsValid()); Assert.False(TestVideoAdapter(false).Enabled);
        var room = new AppointmentRoomContext(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Teste", DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow.AddMinutes(30), TimeZoneInfo.Utc);
        Assert.Throws<DomainValidationException>(() => TestVideoAdapter(false).Configure(room));
        Assert.False(new AppointmentVideoOptions { Enabled = true }.IsValid());
        Assert.False(new AppointmentVideoOptions { Enabled = true, TurnSharedSecret = TestTurnSecret, TurnUrls = ["https://relay.example"] }.IsValid());
        Assert.False(new AppointmentVideoOptions { Enabled = true, TurnSharedSecret = TestTurnSecret, TurnUrls = ["turn:user:password@relay.example"] }.IsValid());
        Assert.True(new AppointmentVideoOptions { Enabled = true, TurnSharedSecret = TestTurnSecret, TurnUrls = ["turns:relay.example:5349?transport=tcp"] }.IsValid());
    }

    private static async Task<(ClaimsPrincipal Office, ClaimsPrincipal Portal, ClaimsPrincipal Admin)> VideoActorsAsync(OfficeScenario s)
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var claims = scope.ServiceProvider.GetRequiredService<IUserClaimsPrincipalFactory<ApplicationUser>>();
        return (await claims.CreateAsync((await users.FindByEmailAsync("colega@example.com"))!),
            await claims.CreateAsync((await users.FindByEmailAsync("appointments-client@example.com"))!),
            await claims.CreateAsync((await users.FindByEmailAsync("admin@example.com"))!));
    }

    private sealed record VideoEvent(string Target, string Kind, string? Peer = null, VideoSignalEnvelope? Signal = null);
    private sealed class CapturedVideoHub : IHubContext<AppointmentVideoHub, IAppointmentVideoClient>
    {
        public ConcurrentQueue<VideoEvent> Events { get; } = new();
        public IHubClients<IAppointmentVideoClient> Clients => new VideoClients(Events);
        public IGroupManager Groups => throw new NotSupportedException();
    }
    private sealed class VideoClients(ConcurrentQueue<VideoEvent> events) : IHubClients<IAppointmentVideoClient>
    {
        public IAppointmentVideoClient Client(string id) => new VideoClient(events, id);
        public IAppointmentVideoClient Clients(IReadOnlyList<string> ids) => new VideoClient(events, string.Join(",", ids));
        public IAppointmentVideoClient All => throw new NotSupportedException();
        public IAppointmentVideoClient AllExcept(IReadOnlyList<string> ids) => throw new NotSupportedException();
        public IAppointmentVideoClient Group(string name) => throw new NotSupportedException();
        public IAppointmentVideoClient GroupExcept(string name, IReadOnlyList<string> ids) => throw new NotSupportedException();
        public IAppointmentVideoClient Groups(IReadOnlyList<string> names) => throw new NotSupportedException();
        public IAppointmentVideoClient User(string id) => throw new NotSupportedException();
        public IAppointmentVideoClient Users(IReadOnlyList<string> ids) => throw new NotSupportedException();
    }
    private sealed class VideoClient(ConcurrentQueue<VideoEvent> events, string target) : IAppointmentVideoClient
    {
        public Task PeerDetails(VideoPeerDescription peer) { events.Enqueue(new(target, "details", peer.ConnectionId)); return Task.CompletedTask; }
        public Task PeerJoined(string id) { events.Enqueue(new(target, "joined", id)); return Task.CompletedTask; }
        public Task PeerLeft(string id) { events.Enqueue(new(target, "left", id)); return Task.CompletedTask; }
        public Task ReceiveSignal(VideoSignalEnvelope message) { events.Enqueue(new(target, "signal", Signal: message)); return Task.CompletedTask; }
        public Task Closed() { events.Enqueue(new(target, "closed")); return Task.CompletedTask; }
    }
}
