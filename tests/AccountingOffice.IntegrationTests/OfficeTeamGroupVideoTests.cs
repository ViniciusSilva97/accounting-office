using System.Security.Claims;
using AccountingOffice.Api.Video;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure.Appointments;
using AccountingOffice.Infrastructure.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Group_video_requires_accepted_admitted_guests_and_removes_only_the_revoked_participant()
    {
        await using var s = await OfficeScenario.CreateAsync();
        var room = await AdmittedRoomAsync(s);
        using var primaryBrowser = await AppointmentPortalBrowserAsync(s.Factory, s.ClientId, s.ContactId);
        var contact = await GuestContactAsync(s, "Convidado da chamada");
        using var guestBrowser = await GuestPortalAsync(s, contact);
        var actors = await VideoActorsAsync(s);
        await using var factory = s.Factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AppointmentVideo:Enabled"] = "true", ["AppointmentVideo:GroupEnabled"] = "true",
                ["AppointmentVideo:LocalTesting"] = "true", ["Realtime:PublicOrigin"] = "https://192.168.3.4:8443",
            }));
        });
        var registry = new VideoRoomRegistry(Options.Create(new AppointmentVideoOptions { GroupEnabled = true }));
        var captured = new CapturedVideoHub();
        ClaimsPrincipal guest;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var user = (await services.GetRequiredService<UserManager<ApplicationUser>>().FindByEmailAsync(GuestEmail(contact)))!;
            guest = await services.GetRequiredService<IUserClaimsPrincipalFactory<ApplicationUser>>().CreateAsync(user);
        }
        async Task Run(Func<VideoSessionCoordinator, Task> action)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            await action(new(registry, scope.ServiceProvider.GetRequiredService<VideoAuthorization>(),
                scope.ServiceProvider.GetRequiredService<IAppointmentVideoMediaAdapter>(), captured));
        }
        Task Join(ClaimsPrincipal principal, string id) => Run(video => video.JoinAsync(principal, id, room.Id,
            DateTimeOffset.UtcNow.AddHours(1), default, protocolVersion: 2));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Join(guest, "guest"));
        var contactInvite = Guid.NewGuid(); var staffInvite = Guid.NewGuid();
        await WithParticipantsAsync(s, service => service.InviteAsync(s.MemberId, room.Id, contactInvite, AppointmentActorKind.ClientContact, contact, default));
        await WithParticipantsAsync(s, service => service.InviteAsync(s.MemberId, room.Id, staffInvite, AppointmentActorKind.OfficeMember, s.AdminId, default));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Join(guest, "guest"));
        await WithParticipantsAsync(s, service => service.AcceptPortalAsync(s.ClientId, contact, room.Id, contactInvite, default));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Join(guest, "guest"));
        await WithParticipantsAsync(s, service => service.AcceptOfficeAsync(s.AdminId, room.Id, staffInvite, default));
        await WithParticipantsAsync(s, service => service.AdmitGuestAsync(s.MemberId, room.Id, contactInvite, default));
        await WithParticipantsAsync(s, service => service.AdmitGuestAsync(s.MemberId, room.Id, staffInvite, default));
        await Assert.ThrowsAsync<DomainValidationException>(() => Run(video => video.JoinAsync(actors.Office, "old", room.Id,
            DateTimeOffset.UtcNow.AddHours(1), default))); // Old clients must refresh before using group signaling.
        await Join(actors.Office, "office"); await Join(actors.Portal, "portal"); await Join(actors.Admin, "staff");
        VideoJoinResult? joined = null;
        await Run(async video => joined = await video.JoinAsync(guest, "guest", room.Id, DateTimeOffset.UtcNow.AddHours(1), default, 2));
        Assert.NotNull(joined); Assert.True(joined.GroupEnabled); Assert.NotNull(joined.Participants); Assert.Equal(3, joined.Participants.Length);
        Assert.Equal(2, joined.Participants.Count(peer => !peer.IsPortal));
        Assert.All(joined.Participants, peer => Assert.False(string.IsNullOrWhiteSpace(peer.Name)));
        Assert.Equal(4, registry.Snapshot().Length);
        Assert.Equal(3, captured.Events.Count(item => item.Kind == "joined" && item.Peer == "guest"));
        await Assert.ThrowsAsync<DomainConflictException>(() => Join(guest, "duplicate"));
        // Same-side pairs now communicate, and every ordered pair is authorized independently.
        foreach (var sender in registry.Snapshot())
            foreach (var receiver in registry.Snapshot().Where(peer => peer != sender))
                await Run(video => video.SignalAsync(sender.ConnectionId, receiver.ConnectionId, new("offer", "v=0\ngroup"), default));
        Assert.Equal(12, captured.Events.Count(item => item.Kind == "signal"));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var access = scope.ServiceProvider.GetRequiredService<IAppointmentRoomAccess>();
            var staff = await access.RequireOfficeAsync(s.AdminId, room.Id, default);
            Assert.True(staff.CanUseVideo); Assert.False(staff.CanManageParticipants);
            Assert.False((await access.RequirePortalAsync(s.ClientId, contact, room.Id, default)).CanManageParticipants);
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => scope.ServiceProvider.GetRequiredService<IAppointmentReceptionService>()
                .FinishAsync(s.AdminId, room.Id, default));
        }
        await Run(video => video.LeaveAsync("guest"));
        Assert.Equal(3, registry.Snapshot().Length); Assert.Equal(3, captured.Events.Count(item => item.Kind == "left" && item.Peer == "guest"));
        await Join(guest, "guest-again");
        await WithParticipantsAsync(s, service => service.RevokeGuestAsync(s.MemberId, room.Id, contactInvite, default));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Run(video => video.SignalAsync("portal", "guest-again", new("offer", "v=0\nrevoked"), default)));
        Assert.Equal(3, registry.Snapshot().Length);
        Assert.Contains(captured.Events, item => item.Target == "guest-again" && item.Kind == "closed");
        Assert.DoesNotContain(captured.Events, item => item.Signal?.Signal.Data.Contains("revoked") == true);
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Join(guest, "return-revoked"));
        // Idle staff sessions are also closed after their invitation is revoked.
        await WithParticipantsAsync(s, service => service.RevokeGuestAsync(s.MemberId, room.Id, staffInvite, default));
        await Run(video => video.RevalidateAsync(default));
        Assert.Equal(2, registry.Snapshot().Length);
        await Run(video => video.SignalAsync("office", "portal", new("offer", "v=0\nremaining"), default));
        await using (var scope = factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IAppointmentReceptionService>().FinishAsync(s.MemberId, room.Id, default);
        await Run(video => video.RevalidateAsync(default)); Assert.Empty(registry.Snapshot());
    }

    [Fact]
    public async Task Concurrent_group_joins_cannot_exceed_the_room_limit()
    {
        var registry = new VideoRoomRegistry(Options.Create(new AppointmentVideoOptions { GroupEnabled = true }));
        var room = Guid.NewGuid();
        var attempts = Enumerable.Range(0, 12).Select(index => Task.Run(() =>
        {
            try
            {
                registry.Join(new(index.ToString(), room, Guid.NewGuid(), false, new ClaimsPrincipal(), DateTimeOffset.UtcNow.AddHours(1)));
                return true;
            }
            catch (DomainConflictException) { return false; }
        }));
        Assert.Equal(4, (await Task.WhenAll(attempts)).Count(admitted => admitted));
        Assert.Equal(4, registry.Snapshot().Length);
    }

    [Fact]
    public void Group_registry_limits_four_distinct_actors_isolates_rooms_and_preserves_remaining_pairs()
    {
        var registry = new VideoRoomRegistry(Options.Create(new AppointmentVideoOptions { GroupEnabled = true }));
        var room = Guid.NewGuid(); var principal = new ClaimsPrincipal();
        VideoPeer Peer(string id, Guid? appointment = null) => new(id, appointment ?? room, Guid.NewGuid(), false,
            principal, DateTimeOffset.UtcNow.AddHours(1), Guid.NewGuid(), id);
        var first = Peer("a"); registry.Join(first); registry.Join(Peer("b")); registry.Join(Peer("c"));
        Assert.Equal(3, registry.Join(Peer("d")).Others.Length);
        Assert.Throws<DomainConflictException>(() => registry.Join(Peer("fifth")));
        Assert.Throws<DomainConflictException>(() => registry.Join(Peer("alias") with { ActorId = first.ActorId }));
        registry.Join(Peer("foreign", Guid.NewGuid()));
        Assert.Throws<DomainAuthorizationException>(() => registry.Pair("a", "foreign"));
        Assert.Throws<DomainAuthorizationException>(() => registry.Pair("a", "a"));
        Assert.Equal(3, registry.Remove("b").Others.Length);
        Assert.Equal("c", registry.Pair("a", "c").Receiver.ConnectionId);
        registry.Join(Peer("replacement"));
        Assert.False(new AppointmentVideoOptions().GroupEnabled);
        Assert.False(TestVideoAdapter().GroupEnabled);
    }
}
