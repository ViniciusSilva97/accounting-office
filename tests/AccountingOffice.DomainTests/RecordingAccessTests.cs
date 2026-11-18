using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Common;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class RecordingAccessTests
{
    private static RecordingFinalization Recording(bool ready = true)
    {
        var now = new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var member = Guid.NewGuid(); var contact = Guid.NewGuid();
        var appointment = new Appointment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), contact,
            Guid.NewGuid(), now.AddMinutes(1), now);
        appointment.Confirm(member, now); now = appointment.StartsAt;
        appointment.Arrive(contact, now); appointment.Admit(member, now);
        var consent = new AppointmentRecordingConsent(Guid.NewGuid(), appointment, member,
            [new(AppointmentActorKind.OfficeMember, member, null, "Equipe"), new(AppointmentActorKind.ClientContact, contact, null, "Cliente")], now);
        consent.Confirm(AppointmentActorKind.OfficeMember, member, consent.PolicyVersion, now);
        consent.Confirm(AppointmentActorKind.ClientContact, contact, consent.PolicyVersion, now);
        var capture = new AppointmentRecordingCapture(Guid.NewGuid(), consent, Guid.NewGuid(), "connection", "presence", "[]", now);
        capture.Appended(0, 100, 1000, now); capture.Seal(now.AddSeconds(1));
        capture.Complete(1, 100, new string('a', 64), now.AddSeconds(2));
        var recording = new RecordingFinalization(capture, now.AddSeconds(3));
        if (ready)
        {
            recording.Begin(now.AddSeconds(3));
            recording.Ready(1, new string('b', 64), 1000, 12, 48, new string('c', 64), now.AddSeconds(4));
        }
        return recording;
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Grants_preserve_separate_permissions_and_revocation_is_a_terminal_milestone(bool watch, bool download)
    {
        var recording = Recording(); var now = recording.FinishedAt!.Value;
        var member = Guid.NewGuid(); var contact = Guid.NewGuid();
        var grant = new RecordingAccessGrant(recording, contact, member, watch, download, now);
        Assert.Equal(recording.Id, grant.RecordingId); Assert.Equal(recording.ClientId, grant.ClientId);
        Assert.Equal(contact, grant.ContactId); Assert.Equal(member, grant.GrantedByMemberId);
        Assert.Equal(watch, grant.CanWatch); Assert.Equal(download, grant.CanDownload); Assert.Equal(now, grant.GrantedAt);
        Assert.Null(grant.RevokedAt); Assert.Null(grant.RevokedByMemberId);
        Assert.Throws<DomainValidationException>(() => grant.Revoke(Guid.Empty, now));
        Assert.Throws<DomainValidationException>(() => grant.Revoke(member, now.AddSeconds(-1)));
        grant.Revoke(member, now.AddSeconds(1)); grant.Revoke(Guid.NewGuid(), now.AddSeconds(2));
        Assert.Equal(now.AddSeconds(1), grant.RevokedAt); Assert.Equal(member, grant.RevokedByMemberId);
    }

    [Theory]
    [InlineData("pending")]
    [InlineData("contact")]
    [InlineData("member")]
    [InlineData("permissions")]
    [InlineData("date")]
    public void Invalid_grants_are_rejected(string invalid)
    {
        var recording = Recording(invalid != "pending");
        var now = recording.FinishedAt ?? recording.CreatedAt;
        Assert.Throws<DomainValidationException>(() => new RecordingAccessGrant(recording,
            invalid == "contact" ? Guid.Empty : Guid.NewGuid(), invalid == "member" ? Guid.Empty : Guid.NewGuid(),
            invalid != "permissions", false, invalid == "date" ? now.AddSeconds(-1) : now));
    }

    [Theory]
    [InlineData(RecordingAccessActivityType.Granted)]
    [InlineData(RecordingAccessActivityType.Revoked)]
    [InlineData(RecordingAccessActivityType.PlaybackRequested)]
    [InlineData(RecordingAccessActivityType.DownloadRequested)]
    public void Audit_identifies_one_typed_actor_and_the_grant_when_applicable(RecordingAccessActivityType type)
    {
        var recording = Guid.NewGuid(); var member = Guid.NewGuid(); var grant = Guid.NewGuid(); var now = DateTimeOffset.UtcNow;
        var activity = new RecordingAccessActivity(recording, member, null, type, now, grant);
        Assert.Equal(recording, activity.RecordingId); Assert.Equal(member, activity.MemberId); Assert.Null(activity.ContactId);
        Assert.Equal(type, activity.Type); Assert.Equal(now, activity.OccurredAt); Assert.Equal(grant, activity.GrantId);
        if (type is RecordingAccessActivityType.PlaybackRequested or RecordingAccessActivityType.DownloadRequested)
        {
            var contact = Guid.NewGuid();
            var portal = new RecordingAccessActivity(recording, null, contact, type, now);
            Assert.Equal(contact, portal.ContactId); Assert.Null(portal.MemberId); Assert.Null(portal.GrantId);
        }
        else
        {
            Assert.Throws<DomainValidationException>(() => new RecordingAccessActivity(recording, null, Guid.NewGuid(), type, now, grant));
            Assert.Throws<DomainValidationException>(() => new RecordingAccessActivity(recording, member, null, type, now));
        }
        Assert.Throws<DomainValidationException>(() => new RecordingAccessActivity(recording, null, null, type, now, grant));
        Assert.Throws<DomainValidationException>(() => new RecordingAccessActivity(recording, member, Guid.NewGuid(), type, now, grant));
        Assert.Throws<DomainValidationException>(() => new RecordingAccessActivity(Guid.Empty, member, null, type, now, grant));
        Assert.Throws<DomainValidationException>(() => new RecordingAccessActivity(recording, Guid.Empty, null, type, now, grant));
        Assert.Throws<DomainValidationException>(() => new RecordingAccessActivity(recording, null, Guid.Empty, type, now, grant));
        Assert.Throws<DomainValidationException>(() => new RecordingAccessActivity(recording, member, null, (RecordingAccessActivityType)999, now, grant));
    }
}
