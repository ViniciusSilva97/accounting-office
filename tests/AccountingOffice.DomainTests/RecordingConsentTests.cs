using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Common;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class RecordingConsentTests
{
    private static (Appointment Room, RecordingConsentActor[] Actors, DateTimeOffset Now) Scenario()
    {
        var now = DateTimeOffset.UtcNow; var contact = Guid.NewGuid(); var host = Guid.NewGuid();
        var room = new Appointment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), contact, Guid.NewGuid(), now.AddMinutes(5), now);
        room.Confirm(host, now); now = room.StartsAt;
        room.Arrive(contact, now); room.Admit(host, now);
        return (room, [new(AppointmentActorKind.OfficeMember, host, null, "Responsável"),
            new(AppointmentActorKind.ClientContact, contact, null, "Solicitante")], now);
    }

    [Fact]
    public void Every_actor_must_confirm_the_exact_policy_and_withdrawal_preserves_the_history()
    {
        var (room, actors, now) = Scenario();
        var request = new AppointmentRecordingConsent(Guid.NewGuid(), room, actors[0].ActorId, actors, now);
        Assert.Equal(RecordingConsentState.Pending, request.State); Assert.All(request.Participants, p => Assert.Null(p.ConfirmedAt));
        Assert.Throws<DomainAuthorizationException>(() => request.Confirm(AppointmentActorKind.ClientContact, Guid.NewGuid(), request.PolicyVersion, now));
        Assert.Throws<DomainConflictException>(() => request.Confirm(actors[0].Kind, actors[0].ActorId, "old-policy", now));
        Assert.True(request.Confirm(actors[0].Kind, actors[0].ActorId, request.PolicyVersion, now));
        Assert.False(request.Confirm(actors[0].Kind, actors[0].ActorId, request.PolicyVersion, now.AddSeconds(1)));
        Assert.Null(request.ConfirmedAt);
        request.Confirm(actors[1].Kind, actors[1].ActorId, request.PolicyVersion, now.AddSeconds(2));
        Assert.Equal(RecordingConsentState.Confirmed, request.State); Assert.Equal(now.AddSeconds(2), request.ConfirmedAt);
        Assert.True(request.Withdraw(actors[1].Kind, actors[1].ActorId, now.AddSeconds(3)));
        Assert.False(request.Withdraw(actors[1].Kind, actors[1].ActorId, now.AddSeconds(4)));
        Assert.Equal(actors[1].ActorId, request.CancelledContactId); Assert.Equal(RecordingConsentState.Cancelled, request.State);
        Assert.All(request.Participants, p => Assert.NotNull(p.ConfirmedAt));
        Assert.Throws<DomainConflictException>(() => request.Confirm(actors[0].Kind, actors[0].ActorId, request.PolicyVersion, now.AddSeconds(5)));
    }

    [Fact]
    public void Confirmation_is_bound_to_typed_actors_admission_snapshot_and_time_window()
    {
        var (room, actors, now) = Scenario();
        Assert.Throws<DomainAuthorizationException>(() => new AppointmentRecordingConsent(Guid.NewGuid(), room, Guid.NewGuid(), actors, now));
        Assert.Throws<DomainValidationException>(() => new AppointmentRecordingConsent(Guid.NewGuid(), room, actors[0].ActorId, [actors[0]], now));
        Assert.Throws<DomainValidationException>(() => new AppointmentRecordingConsent(Guid.NewGuid(), room, actors[0].ActorId, [actors[0], actors[0]], now));
        Assert.Throws<DomainValidationException>(() => new AppointmentRecordingConsent(Guid.NewGuid(), room, actors[0].ActorId, actors, room.EndsAt));
        var request = new AppointmentRecordingConsent(Guid.NewGuid(), room, actors[0].ActorId, actors, now);
        Assert.Throws<DomainConflictException>(() => request.Confirm(actors[0].Kind, actors[0].ActorId, request.PolicyVersion, room.EndsAt));
        Assert.Throws<DomainConflictException>(() => request.Confirm(actors[0].Kind, actors[0].ActorId, request.PolicyVersion, now.AddSeconds(-1)));
        Assert.Throws<DomainValidationException>(() => request.Invalidate((RecordingConsentCancellation)999, now));
        Assert.Throws<DomainValidationException>(() => request.Invalidate(RecordingConsentCancellation.ParticipantsChanged, now.AddSeconds(-1)));
        var guest = new RecordingConsentActor(AppointmentActorKind.ClientContact, Guid.NewGuid(), Guid.NewGuid(), "Convidado");
        var first = actors.Append(guest).ToArray();
        Assert.Equal(AppointmentRecordingConsent.Roster(first), AppointmentRecordingConsent.Roster(first.Reverse()));
        Assert.NotEqual(AppointmentRecordingConsent.Roster(first), AppointmentRecordingConsent.Roster(actors.Append(guest with { InvitationId = Guid.NewGuid() })));
        var invalid = guest with { ActorId = Guid.Empty };
        Assert.Throws<DomainValidationException>(() => new AppointmentRecordingConsent(Guid.NewGuid(), room, actors[0].ActorId, actors.Append(invalid).ToArray(), now));
    }
}
