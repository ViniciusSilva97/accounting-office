using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Common;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class AppointmentParticipantTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Host = Guid.NewGuid();
    private static Appointment Booking(bool confirmed = true, bool started = false)
    {
        var item = new Appointment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Now.AddHours(1), Now);
        if (confirmed) item.Confirm(Host, Now);
        if (started) { item.Arrive(item.RequestedById, item.StartsAt); item.Admit(Host, item.StartsAt); }
        return item;
    }

    [Theory]
    [InlineData(AppointmentActorKind.ClientContact)]
    [InlineData(AppointmentActorKind.OfficeMember)]
    public void Guests_accept_their_own_invitation_and_require_individual_admission(AppointmentActorKind kind)
    {
        var item = Booking(); var id = Guid.NewGuid();
        var guest = new AppointmentParticipant(Guid.NewGuid(), item, kind, id, Host, Now);
        Assert.Equal(id, guest.GuestId); Assert.Equal(item.Id, guest.AppointmentId);
        var invited = new AppointmentParticipantActivity(guest, Host, AppointmentActorKind.OfficeMember, AppointmentParticipantAction.Invited);
        Assert.Equal(Host, invited.MemberId); Assert.Null(invited.ContactId);
        Assert.Throws<DomainValidationException>(() => new AppointmentParticipantActivity(guest, Host, AppointmentActorKind.OfficeMember, (AppointmentParticipantAction)90));
        Assert.Throws<DomainValidationException>(() => new AppointmentParticipantActivity(guest, Host, AppointmentActorKind.OfficeMember, AppointmentParticipantAction.Admitted));
        Assert.Throws<DomainAuthorizationException>(() => guest.Accept(item, Guid.NewGuid(), kind, Now));
        Assert.Throws<DomainAuthorizationException>(() => guest.Accept(item, id,
            kind == AppointmentActorKind.ClientContact ? AppointmentActorKind.OfficeMember : AppointmentActorKind.ClientContact, Now));
        Assert.Throws<DomainValidationException>(() => guest.Admit(item, Host, item.StartsAt));
        Assert.True(guest.Accept(item, id, kind, Now));
        Assert.False(guest.Accept(item, id, kind, Now));
        var accepted = new AppointmentParticipantActivity(guest, id, kind, AppointmentParticipantAction.Accepted);
        Assert.Equal(kind == AppointmentActorKind.ClientContact ? (Guid?)id : null, accepted.ContactId);
        Assert.Equal(kind == AppointmentActorKind.OfficeMember ? (Guid?)id : null, accepted.MemberId);
        Assert.Throws<DomainAuthorizationException>(() => new AppointmentParticipantActivity(guest, Guid.NewGuid(), kind, AppointmentParticipantAction.Accepted));
        Assert.Throws<DomainAuthorizationException>(() => new AppointmentParticipantActivity(guest, id, kind, AppointmentParticipantAction.Invited));
        Assert.Throws<DomainValidationException>(() => guest.Admit(item, Host, item.StartsAt));
        item.Arrive(item.RequestedById, item.StartsAt); item.Admit(Host, item.StartsAt);
        Assert.Throws<DomainAuthorizationException>(() => guest.Admit(item, Guid.NewGuid(), item.StartsAt));
        Assert.True(guest.Admit(item, Host, item.StartsAt));
        Assert.False(guest.Admit(item, Host, item.StartsAt));
        Assert.Equal(item.StartsAt, guest.AdmittedAt); Assert.Equal(Host, guest.AdmittedById);
        Assert.Equal(item.StartsAt, new AppointmentParticipantActivity(guest, Host, AppointmentActorKind.OfficeMember,
            AppointmentParticipantAction.Admitted).OccurredAt);
        Assert.Throws<DomainAuthorizationException>(() => guest.Revoke(item, Guid.NewGuid(), item.StartsAt));
        Assert.True(guest.Revoke(item, Host, item.StartsAt));
        Assert.False(guest.Revoke(item, Host, item.StartsAt));
        Assert.Throws<DomainAuthorizationException>(() => guest.Accept(item, id, kind, item.StartsAt));
        Assert.Throws<DomainValidationException>(() => guest.Admit(item, Host, item.StartsAt));
        Assert.Equal(Host, guest.RevokedById);
        Assert.Equal(guest.Id, new AppointmentParticipantActivity(guest, Host, AppointmentActorKind.OfficeMember,
            AppointmentParticipantAction.Revoked).ParticipantId);
    }

    [Fact]
    public void Invalid_primary_or_unconfirmed_participants_cannot_be_invited()
    {
        var item = Booking();
        Assert.Throws<DomainValidationException>(() => new AppointmentParticipant(Guid.Empty, item, AppointmentActorKind.OfficeMember, Guid.NewGuid(), Host, Now));
        Assert.Throws<DomainValidationException>(() => new AppointmentParticipant(Guid.NewGuid(), item, AppointmentActorKind.OfficeMember, Guid.Empty, Host, Now));
        Assert.Throws<DomainValidationException>(() => new AppointmentParticipant(Guid.NewGuid(), item, (AppointmentActorKind)90, Guid.NewGuid(), Host, Now));
        Assert.Throws<DomainAuthorizationException>(() => new AppointmentParticipant(Guid.NewGuid(), item, AppointmentActorKind.OfficeMember, Guid.NewGuid(), Guid.NewGuid(), Now));
        Assert.Throws<DomainValidationException>(() => new AppointmentParticipant(Guid.NewGuid(), item, AppointmentActorKind.OfficeMember, Host, Host, Now));
        Assert.Throws<DomainValidationException>(() => new AppointmentParticipant(Guid.NewGuid(), item, AppointmentActorKind.ClientContact, item.RequestedById, Host, Now));
        Assert.Throws<DomainValidationException>(() => new AppointmentParticipant(Guid.NewGuid(), Booking(false), AppointmentActorKind.ClientContact, Guid.NewGuid(), Host, Now));
        Assert.Throws<DomainValidationException>(() => new AppointmentParticipant(Guid.NewGuid(), item, AppointmentActorKind.ClientContact, Guid.NewGuid(), Host, item.EndsAt));
    }

    [Fact]
    public void Guest_state_does_not_reopen_after_finish_expiration_or_with_another_booking()
    {
        var item = Booking(started: true); var id = Guid.NewGuid();
        var guest = new AppointmentParticipant(Guid.NewGuid(), item, AppointmentActorKind.ClientContact, id, Host, item.StartsAt);
        Assert.Throws<DomainValidationException>(() => guest.Accept(item, id, guest.Kind, Now));
        Assert.Throws<DomainAuthorizationException>(() => guest.Accept(Booking(), id, guest.Kind, item.StartsAt));
        guest.Accept(item, id, guest.Kind, item.StartsAt.AddMinutes(1));
        Assert.Throws<DomainValidationException>(() => guest.Admit(item, Host, item.StartsAt));
        guest.Admit(item, Host, item.StartsAt.AddMinutes(1));
        Assert.Throws<DomainValidationException>(() => guest.Revoke(item, Host, item.StartsAt));
        Assert.Throws<DomainValidationException>(() => guest.Revoke(item, Host, item.EndsAt));
        item.Finish(Host, item.StartsAt.AddMinutes(2));
        Assert.Throws<DomainValidationException>(() => guest.Revoke(item, Host, item.StartsAt.AddMinutes(3)));
        Assert.Throws<DomainValidationException>(() => new AppointmentParticipant(Guid.NewGuid(), item, guest.Kind, Guid.NewGuid(), Host, item.StartsAt.AddMinutes(3)));
        var cancelled = Booking(); var invitation = new AppointmentParticipant(Guid.NewGuid(), cancelled, guest.Kind, id, Host, Now);
        cancelled.Cancel(Host, AppointmentActorKind.OfficeMember, Now);
        Assert.Throws<DomainValidationException>(() => invitation.Accept(cancelled, id, guest.Kind, Now));
    }
}
