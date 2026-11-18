using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Appointments;

public enum RecordingRemovalReason { Administrator, RetentionExpired }
public enum RecordingRemovalFailure { None, InUse, Storage }

// Append-only removal request plus resumable cleanup. Upload and finalization receipts remain immutable.
public sealed class RecordingRemoval : Entity
{
    private RecordingRemoval() { }
    public RecordingRemoval(AppointmentRecordingCapture capture, RecordingFinalization? job,
        Guid? memberId, int retentionDays, DateTimeOffset now) : base(capture.Id)
    {
        if (!CanRemove(capture, job) || now < (job?.FinishedAt ?? capture.InterruptedAt)
            || memberId == Guid.Empty || (memberId is null ? retentionDays is < 1 or > 3650 : retentionDays != 0))
            throw new DomainValidationException("Somente gravações encerradas podem ser removidas com autorização ou prazo válido.");
        OfficeId = capture.OfficeId; ClientId = capture.ClientId; AppointmentId = capture.AppointmentId;
        RequestedByMemberId = memberId; RetentionDays = retentionDays;
        Reason = memberId is null ? RecordingRemovalReason.RetentionExpired : RecordingRemovalReason.Administrator;
        UploadBytes = capture.Bytes + (capture.State == RecordingCaptureState.Interrupted ? 2097152 : 0);
        ProcessingBytes = job?.ReservedBytes ?? 0;
        RequestedAt = now.ToUniversalTime(); NextAttemptAt = RequestedAt;
    }
    public Guid OfficeId { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid AppointmentId { get; private set; }
    public Guid? RequestedByMemberId { get; private set; }
    public RecordingRemovalReason Reason { get; private set; }
    public int RetentionDays { get; private set; }
    public long UploadBytes { get; private set; }
    public long ProcessingBytes { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public DateTimeOffset NextAttemptAt { get; private set; }
    public int Attempts { get; private set; }
    public RecordingRemovalFailure Failure { get; private set; }
    public DateTimeOffset? RemovedAt { get; private set; }

    public static bool CanRemove(AppointmentRecordingCapture capture, RecordingFinalization? job) =>
        capture.State == RecordingCaptureState.Interrupted && job is null
        || capture.State == RecordingCaptureState.AwaitingValidation && job is not null && job.Id == capture.Id
            && job.State is RecordingFinalizationState.Ready or RecordingFinalizationState.Failed;

    public void Defer(RecordingRemovalFailure failure, DateTimeOffset now)
    {
        RequirePending(now);
        if (failure is not (RecordingRemovalFailure.InUse or RecordingRemovalFailure.Storage))
            throw new DomainValidationException("Falha de remoção inválida.");
        Attempts = Math.Min(1000000, Attempts + 1); Failure = failure;
        NextAttemptAt = now.AddMinutes(1).ToUniversalTime();
    }
    public void Complete(DateTimeOffset now)
    {
        RequirePending(now); Attempts = Math.Min(1000000, Attempts + 1);
        RemovedAt = now.ToUniversalTime(); Failure = RecordingRemovalFailure.None;
    }
    private void RequirePending(DateTimeOffset now)
    {
        if (RemovedAt is not null || now < RequestedAt) throw new DomainConflictException("A remoção já foi encerrada ou possui data inválida.");
    }
}
