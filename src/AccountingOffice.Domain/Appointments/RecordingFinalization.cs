using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Appointments;

public enum RecordingFinalizationState { Pending, Processing, Ready, Failed }
public enum RecordingFinalizationFailure { None, InvalidMedia, Storage, Timeout, Quota, AttemptsExhausted }

// Operational processing state, separate from the immutable upload receipt.
public sealed class RecordingFinalization : Entity
{
    public const int MaximumAttempts = 3;
    public const string CurrentValidationPolicy = "webm-v2/1";
    private RecordingFinalization() { }

    public RecordingFinalization(AppointmentRecordingCapture capture, DateTimeOffset now) : base(capture.Id)
    {
        if (capture.State != RecordingCaptureState.AwaitingValidation || capture.CompletedAt is null
            || capture.SealedAt is null || capture.ManifestHash is null || capture.Bytes <= 0)
            throw new DomainConflictException("Somente envios completos podem ser processados.");
        OfficeId = capture.OfficeId;
        ClientId = capture.ClientId;
        AppointmentId = capture.AppointmentId;
        SourceBytes = capture.Bytes;
        SourceChunks = capture.Chunks;
        ManifestHash = capture.ManifestHash;
        MaximumDurationMilliseconds = Math.Max(1, (long)(capture.SealedAt.Value - capture.StartedAt).TotalMilliseconds + 3000);
        CreatedAt = now.ToUniversalTime();
        NextAttemptAt = CreatedAt;
    }

    public Guid OfficeId { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid AppointmentId { get; private set; }
    public long SourceBytes { get; private set; }
    public int SourceChunks { get; private set; }
    public string ManifestHash { get; private set; } = "";
    public long MaximumDurationMilliseconds { get; private set; }
    public string ValidationPolicy { get; private set; } = CurrentValidationPolicy;
    public DateTimeOffset CreatedAt { get; private set; }
    public RecordingFinalizationState State { get; private set; }
    public int Attempts { get; private set; }
    public long ReservedBytes { get; private set; }
    public DateTimeOffset NextAttemptAt { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }
    public RecordingFinalizationFailure Failure { get; private set; }
    public string? MediaHash { get; private set; }
    public string? DecoderBuildHash { get; private set; }
    public long DurationMilliseconds { get; private set; }
    public long VideoFrames { get; private set; }
    public long AudioFrames { get; private set; }

    public int Begin(DateTimeOffset now)
    {
        RequireMutable(now);
        if (State == RecordingFinalizationState.Pending && now < NextAttemptAt)
            throw new DomainConflictException("A próxima tentativa ainda não está disponível.");
        if (Attempts >= MaximumAttempts) throw new DomainConflictException("O limite de tentativas foi atingido.");
        Attempts++;
        // Keep prior reservations charged: a disconnected old process may still own its staging file.
        ReservedBytes = checked(ReservedBytes + SourceBytes);
        State = RecordingFinalizationState.Processing;
        StartedAt = now.ToUniversalTime();
        Failure = RecordingFinalizationFailure.None;
        return Attempts;
    }

    public void DeferForQuota(DateTimeOffset now)
    {
        RequireMutable(now);
        State = RecordingFinalizationState.Pending;
        Failure = RecordingFinalizationFailure.Quota;
        NextAttemptAt = now.AddSeconds(30).ToUniversalTime();
    }

    public void Ready(int attempt, string hash, long durationMilliseconds, long videoFrames, long audioFrames, string decoderBuildHash, DateTimeOffset now)
    {
        RequireAttempt(attempt, now);
        if (!IsHash(hash) || !IsHash(decoderBuildHash)
            || durationMilliseconds <= 0 || durationMilliseconds > MaximumDurationMilliseconds || videoFrames <= 0 || audioFrames <= 0)
            throw new DomainValidationException("A mídia não possui validação completa.");
        MediaHash = hash;
        DecoderBuildHash = decoderBuildHash;
        DurationMilliseconds = durationMilliseconds;
        VideoFrames = videoFrames;
        AudioFrames = audioFrames;
        State = RecordingFinalizationState.Ready;
        FinishedAt = now.ToUniversalTime();
    }

    public void Fail(int attempt, RecordingFinalizationFailure failure, bool retry, DateTimeOffset now)
    {
        RequireAttempt(attempt, now);
        if (failure is not (RecordingFinalizationFailure.InvalidMedia or RecordingFinalizationFailure.Storage or RecordingFinalizationFailure.Timeout))
            throw new DomainValidationException("Motivo de falha inválido.");
        Failure = failure;
        State = retry && Attempts < MaximumAttempts ? RecordingFinalizationState.Pending : RecordingFinalizationState.Failed;
        if (State == RecordingFinalizationState.Failed) FinishedAt = now.ToUniversalTime();
        else NextAttemptAt = now.AddSeconds(30).ToUniversalTime();
    }

    public void Exhaust(DateTimeOffset now)
    {
        RequireMutable(now);
        if (Attempts < MaximumAttempts) throw new DomainConflictException("Ainda existem tentativas disponíveis.");
        Failure = RecordingFinalizationFailure.AttemptsExhausted;
        State = RecordingFinalizationState.Failed;
        FinishedAt = now.ToUniversalTime();
    }

    private void RequireAttempt(int attempt, DateTimeOffset now)
    {
        RequireMutable(now);
        if (State != RecordingFinalizationState.Processing || attempt != Attempts || StartedAt is null || now < StartedAt)
            throw new DomainConflictException("Esta tentativa de processamento foi substituída.");
    }

    private void RequireMutable(DateTimeOffset now)
    {
        if (now < CreatedAt || State is RecordingFinalizationState.Ready or RecordingFinalizationState.Failed)
            throw new DomainConflictException("O processamento já foi encerrado.");
    }

    private static bool IsHash(string value) => value.Length == 64 && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
