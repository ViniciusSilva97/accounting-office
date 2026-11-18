using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Common;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class RecordingRemovalTests
{
    private static (AppointmentRecordingCapture Capture, RecordingFinalization? Job, DateTimeOffset Now) Fixture(string state = "ready")
    {
        var now = new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var member = Guid.NewGuid(); var contact = Guid.NewGuid();
        var appointment = new Appointment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), contact, Guid.NewGuid(), now.AddMinutes(1), now);
        appointment.Confirm(member, now); now = appointment.StartsAt; appointment.Arrive(contact, now); appointment.Admit(member, now);
        var consent = new AppointmentRecordingConsent(Guid.NewGuid(), appointment, member,
            [new(AppointmentActorKind.OfficeMember, member, null, "Equipe"), new(AppointmentActorKind.ClientContact, contact, null, "Cliente")], now);
        consent.Confirm(AppointmentActorKind.OfficeMember, member, consent.PolicyVersion, now);
        consent.Confirm(AppointmentActorKind.ClientContact, contact, consent.PolicyVersion, now);
        var capture = new AppointmentRecordingCapture(Guid.NewGuid(), consent, Guid.NewGuid(), "connection", "presence", "[]", now);
        capture.Appended(0, 100, 1000, now);
        if (state == "capturing") return (capture, null, now);
        if (state == "interrupted") { capture.Interrupt(now.AddSeconds(1)); return (capture, null, now.AddSeconds(2)); }
        capture.Seal(now.AddSeconds(1)); capture.Complete(1, 100, new string('a', 64), now.AddSeconds(2));
        var job = new RecordingFinalization(capture, now.AddSeconds(3));
        if (state == "pending") return (capture, job, now.AddSeconds(4));
        job.Begin(now.AddSeconds(3));
        if (state == "ready") job.Ready(1, new string('b', 64), 1000, 12, 48, new string('c', 64), now.AddSeconds(4));
        else job.Fail(1, RecordingFinalizationFailure.InvalidMedia, false, now.AddSeconds(4));
        return (capture, job, now.AddSeconds(5));
    }

    [Theory]
    [InlineData("ready")]
    [InlineData("failed")]
    [InlineData("interrupted")]
    public void Removal_preserves_receipts_and_releases_only_after_a_terminal_cleanup(string state)
    {
        var (capture, job, now) = Fixture(state); var member = Guid.NewGuid();
        var removal = new RecordingRemoval(capture, job, member, 0, now);
        Assert.Equal(capture.Id, removal.Id); Assert.Equal(capture.OfficeId, removal.OfficeId);
        Assert.Equal(capture.ClientId, removal.ClientId); Assert.Equal(capture.AppointmentId, removal.AppointmentId);
        Assert.Equal(member, removal.RequestedByMemberId); Assert.Equal(RecordingRemovalReason.Administrator, removal.Reason);
        Assert.Equal(0, removal.RetentionDays); Assert.Equal(now, removal.RequestedAt); Assert.Null(removal.RemovedAt);
        Assert.Equal(state == "interrupted" ? 2097252 : 100, removal.UploadBytes);
        Assert.Equal(job?.ReservedBytes ?? 0, removal.ProcessingBytes);
        removal.Defer(RecordingRemovalFailure.InUse, now); removal.Defer(RecordingRemovalFailure.Storage, now.AddMinutes(1));
        Assert.Equal(2, removal.Attempts); Assert.Equal(now.AddMinutes(2), removal.NextAttemptAt);
        Assert.Equal(RecordingRemovalFailure.Storage, removal.Failure);
        removal.Complete(now.AddMinutes(2)); Assert.Equal(now.AddMinutes(2), removal.RemovedAt);
        Assert.Equal(RecordingRemovalFailure.None, removal.Failure);
        Assert.Throws<DomainConflictException>(() => removal.Defer(RecordingRemovalFailure.Storage, now.AddMinutes(3)));
        Assert.Throws<DomainConflictException>(() => removal.Complete(now.AddMinutes(3)));
        Assert.Equal(state == "interrupted" ? RecordingCaptureState.Interrupted : RecordingCaptureState.AwaitingValidation, capture.State);
    }

    [Theory]
    [InlineData("capturing")]
    [InlineData("pending")]
    public void Active_uploads_or_processors_cannot_be_removed(string state)
    {
        var (capture, job, now) = Fixture(state);
        Assert.False(RecordingRemoval.CanRemove(capture, job));
        Assert.Throws<DomainValidationException>(() => new RecordingRemoval(capture, job, Guid.NewGuid(), 0, now));
    }

    [Fact]
    public void Retention_snapshots_its_policy_and_rejects_invalid_authority_or_dates()
    {
        var (capture, job, now) = Fixture();
        var expired = new RecordingRemoval(capture, job, null, 30, now);
        Assert.Equal(RecordingRemovalReason.RetentionExpired, expired.Reason); Assert.Null(expired.RequestedByMemberId); Assert.Equal(30, expired.RetentionDays);
        Assert.Throws<DomainValidationException>(() => new RecordingRemoval(capture, job, null, 0, now));
        Assert.Throws<DomainValidationException>(() => new RecordingRemoval(capture, job, null, 3651, now));
        Assert.Throws<DomainValidationException>(() => new RecordingRemoval(capture, job, Guid.Empty, 0, now));
        Assert.Throws<DomainValidationException>(() => new RecordingRemoval(capture, job, Guid.NewGuid(), 30, now));
        Assert.Throws<DomainValidationException>(() => new RecordingRemoval(capture, job, Guid.NewGuid(), 0, job!.CreatedAt));
        Assert.Throws<DomainValidationException>(() => expired.Defer(RecordingRemovalFailure.None, now));
        Assert.Throws<DomainConflictException>(() => expired.Complete(now.AddSeconds(-1)));
    }
}
