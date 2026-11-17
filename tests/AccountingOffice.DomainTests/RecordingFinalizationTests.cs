using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Common;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class RecordingFinalizationTests
{
    private static (AppointmentRecordingCapture Capture, DateTimeOffset Now) Capture(bool complete = true)
    {
        var requested = new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var member = Guid.NewGuid(); var contact = Guid.NewGuid();
        var room = new Appointment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), contact, Guid.NewGuid(), requested.AddMinutes(1), requested);
        room.Confirm(member, requested);
        var now = room.StartsAt;
        room.Arrive(contact, now); room.Admit(member, now);
        var consent = new AppointmentRecordingConsent(Guid.NewGuid(), room, member,
            [new(AppointmentActorKind.OfficeMember, member, null, "Responsável"),
             new(AppointmentActorKind.ClientContact, contact, null, "Cliente")], now);
        consent.Confirm(AppointmentActorKind.OfficeMember, member, consent.PolicyVersion, now);
        consent.Confirm(AppointmentActorKind.ClientContact, contact, consent.PolicyVersion, now);
        var row = new AppointmentRecordingCapture(Guid.NewGuid(), consent, Guid.NewGuid(), "connection", "version", "[]", now);
        if (complete)
        {
            row.Appended(0, 100, 1000, now);
            row.Seal(now.AddSeconds(2));
            row.Complete(1, 100, new string('a', 64), now.AddSeconds(3));
        }
        return (row, now.AddSeconds(4));
    }

    [Fact]
    public void Only_complete_uploads_can_enter_finalization()
    {
        var (source, now) = Capture(false);
        Assert.Throws<DomainConflictException>(() => new RecordingFinalization(source, now));
        source.Interrupt(now);
        Assert.Throws<DomainConflictException>(() => new RecordingFinalization(source, now));
    }

    [Fact]
    public void Verified_media_becomes_terminal_without_rewriting_the_upload_receipt()
    {
        var (source, now) = Capture();
        var job = new RecordingFinalization(source, now);
        Assert.Equal(source.Id, job.Id); Assert.Equal(source.OfficeId, job.OfficeId);
        Assert.Equal(source.ClientId, job.ClientId); Assert.Equal(source.AppointmentId, job.AppointmentId);
        var attempt = job.Begin(now);
        Assert.Equal(100, job.ReservedBytes);
        job.Ready(attempt, new string('b', 64), 1200, 14, 61, new string('c', 64), now.AddSeconds(1));
        Assert.Equal(RecordingFinalization.CurrentValidationPolicy, job.ValidationPolicy);
        Assert.Equal(new string('c', 64), job.DecoderBuildHash);
        Assert.Equal(RecordingFinalizationState.Ready, job.State);
        Assert.Equal(RecordingCaptureState.AwaitingValidation, source.State);
        Assert.Equal(source.ManifestHash, job.ManifestHash);
        Assert.Throws<DomainConflictException>(() => job.Begin(now.AddSeconds(2)));
        Assert.Throws<DomainConflictException>(() => job.Fail(attempt, RecordingFinalizationFailure.Storage, true, now.AddSeconds(2)));
    }

    [Fact]
    public void Retry_is_delayed_and_old_attempt_cannot_finish_the_new_one()
    {
        var (source, now) = Capture();
        var job = new RecordingFinalization(source, now);
        var first = job.Begin(now);
        job.Fail(first, RecordingFinalizationFailure.Storage, true, now);
        Assert.Throws<DomainConflictException>(() => job.Begin(now.AddSeconds(29)));
        var second = job.Begin(now.AddSeconds(30));
        Assert.Equal(200, job.ReservedBytes);
        Assert.Throws<DomainConflictException>(() => job.Ready(first, new string('b', 64), 1200, 14, 61, new string('c', 64), now.AddSeconds(31)));
        job.Ready(second, new string('b', 64), 1200, 14, 61, new string('c', 64), now.AddSeconds(31));
    }

    [Fact]
    public void Three_transient_failures_are_terminal_and_reservations_remain_conservative()
    {
        var (source, now) = Capture();
        var job = new RecordingFinalization(source, now);
        for (var i = 0; i < 3; i++)
        {
            var time = now.AddSeconds(i * 30);
            var attempt = job.Begin(time);
            job.Fail(attempt, RecordingFinalizationFailure.Timeout, true, time);
        }
        Assert.Equal(RecordingFinalizationState.Failed, job.State);
        Assert.Equal(3, job.Attempts); Assert.Equal(300, job.ReservedBytes);
        Assert.Throws<DomainConflictException>(() => job.Begin(now.AddMinutes(2)));
    }

    [Fact]
    public void Interrupted_attempts_can_be_recovered_but_not_retried_forever()
    {
        var (source, now) = Capture();
        var job = new RecordingFinalization(source, now);
        job.Begin(now); job.Begin(now.AddSeconds(1)); job.Begin(now.AddSeconds(2));
        Assert.Throws<DomainConflictException>(() => job.Begin(now.AddSeconds(3)));
        job.Exhaust(now.AddSeconds(3));
        Assert.Equal(RecordingFinalizationFailure.AttemptsExhausted, job.Failure);
        Assert.Equal(RecordingFinalizationState.Failed, job.State);
    }

    [Fact]
    public void Quota_wait_does_not_consume_attempts_or_allow_early_processing()
    {
        var (source, now) = Capture();
        var job = new RecordingFinalization(source, now);
        job.DeferForQuota(now);
        Assert.Equal(0, job.Attempts); Assert.Equal(0, job.ReservedBytes);
        Assert.Throws<DomainConflictException>(() => job.Begin(now.AddSeconds(1)));
        Assert.Throws<DomainConflictException>(() => job.Exhaust(now));
        Assert.Equal(1, job.Begin(now.AddSeconds(30)));
    }

    [Theory]
    [InlineData("hash")]
    [InlineData("duration")]
    [InlineData("video")]
    [InlineData("audio")]
    [InlineData("decoder")]
    public void Invalid_inspection_never_sets_ready(string failure)
    {
        var (source, now) = Capture();
        var job = new RecordingFinalization(source, now);
        job.Begin(now);
        Assert.Throws<DomainValidationException>(() => job.Ready(1, failure == "hash" ? "invalid" : new string('b', 64),
            failure == "duration" ? 5001 : 1200, failure == "video" ? 0 : 14, failure == "audio" ? 0 : 61,
            failure == "decoder" ? "" : new string('c', 64), now));
        Assert.Equal(RecordingFinalizationState.Processing, job.State);
        job.Fail(1, RecordingFinalizationFailure.InvalidMedia, false, now);
        Assert.Equal(RecordingFinalizationState.Failed, job.State);
    }
}
