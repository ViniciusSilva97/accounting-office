using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Common;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class RecordingCaptureTests
{
    private static (AppointmentRecordingCapture Capture, DateTimeOffset Now) Create()
    {
        var requested = DateTimeOffset.UtcNow; var host = Guid.NewGuid(); var contact = Guid.NewGuid();
        var room = new Appointment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), contact, Guid.NewGuid(), requested.AddMinutes(1), requested);
        room.Confirm(host, requested); var now = room.StartsAt; room.Arrive(contact, now); room.Admit(host, now);
        var consent = new AppointmentRecordingConsent(Guid.NewGuid(), room, host,
            [new(AppointmentActorKind.OfficeMember, host, null, "Responsável"), new(AppointmentActorKind.ClientContact, contact, null, "Cliente")], now);
        consent.Confirm(AppointmentActorKind.OfficeMember, host, consent.PolicyVersion, now);
        consent.Confirm(AppointmentActorKind.ClientContact, contact, consent.PolicyVersion, now);
        return (new(Guid.NewGuid(), consent, Guid.NewGuid(), "opaque-connection", "membership-version", "[]", now), now);
    }
    [Fact]
    public void Lease_expiry_and_interruption_cannot_publish_or_resume_capture()
    {
        var (capture, now) = Create();
        capture.Renew(now.AddSeconds(2)); Assert.Equal(now.AddSeconds(12), capture.LeaseUntil);
        Assert.Throws<DomainConflictException>(() => capture.Renew(now.AddSeconds(12)));
        capture.Interrupt(now.AddSeconds(12)); capture.Interrupt(now.AddSeconds(13));
        Assert.Equal(RecordingCaptureState.Interrupted, capture.State); Assert.Equal(now.AddSeconds(12), capture.InterruptedAt);
        Assert.Throws<DomainConflictException>(() => capture.Seal(now.AddSeconds(13)));
        Assert.Null(capture.CompletedAt);
    }
    [Fact]
    public void Seal_has_a_fixed_short_deadline_and_complete_requires_all_receipts()
    {
        var (capture, now) = Create();
        capture.Appended(0, 12, 100, now);
        Assert.Throws<DomainConflictException>(() => capture.Appended(2, 1, 100, now));
        Assert.Throws<DomainConflictException>(() => capture.Appended(1, 89, 100, now));
        Assert.Throws<DomainConflictException>(() => capture.Complete(1, 12, new string('a', 64), now));
        capture.Seal(now.AddSeconds(1)); capture.Seal(now.AddSeconds(5));
        Assert.Equal(now.AddSeconds(21), capture.UploadUntil);
        capture.Appended(1, 2, 100, now.AddSeconds(20));
        Assert.Throws<DomainConflictException>(() => capture.Appended(2, 1, 100, now.AddSeconds(21)));
        capture.Complete(2, 14, new string('a', 64), now.AddSeconds(20));
        capture.Complete(2, 14, new string('a', 64), now.AddSeconds(20));
        Assert.Equal(RecordingCaptureState.AwaitingValidation, capture.State);
        Assert.Throws<DomainConflictException>(() => capture.Complete(2, 15, new string('a', 64), now.AddSeconds(20)));
        Assert.Throws<DomainConflictException>(() => capture.Appended(2, 1, 100, now.AddSeconds(20)));
    }
}
