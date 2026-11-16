using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Appointments;

public enum RecordingCaptureState { Capturing, Closing, AwaitingValidation, Interrupted }

// Receipt states only. AwaitingValidation never means playable, published or downloadable.
public sealed class AppointmentRecordingCapture : Entity
{
    private AppointmentRecordingCapture() { }
    public AppointmentRecordingCapture(Guid id, AppointmentRecordingConsent consent, Guid userId, string connectionId,
        string presenceVersion, string guards, DateTimeOffset now) : base(id)
    {
        if (id == Guid.Empty || userId == Guid.Empty || string.IsNullOrWhiteSpace(connectionId) || connectionId.Length > 128
            || string.IsNullOrWhiteSpace(presenceVersion) || presenceVersion.Length > 64 || guards.Length > 12000)
            throw new DomainValidationException("Confira a sessão de gravação.");
        if (consent.State != RecordingConsentState.Confirmed || now >= consent.ExpiresAt || now < consent.RequestedAt)
            throw new DomainConflictException("A gravação depende das confirmações atuais de todos.");
        ConsentId = consent.Id; AppointmentId = consent.AppointmentId; OfficeId = consent.OfficeId; ClientId = consent.ClientId;
        RecorderUserId = userId; RecorderMemberId = consent.RequestedById; ConnectionId = connectionId;
        PresenceVersion = presenceVersion; Guards = guards; StartedAt = now.ToUniversalTime(); EndsAt = consent.ExpiresAt;
        LeaseUntil = Minimum(now.AddSeconds(10), EndsAt);
    }
    public Guid ConsentId { get; private set; }
    public Guid AppointmentId { get; private set; }
    public Guid OfficeId { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid RecorderUserId { get; private set; }
    public Guid RecorderMemberId { get; private set; }
    public string ConnectionId { get; private set; } = "";
    public string PresenceVersion { get; private set; } = "";
    public string Guards { get; private set; } = "";
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset EndsAt { get; private set; }
    public RecordingCaptureState State { get; private set; }
    public DateTimeOffset LeaseUntil { get; private set; }
    public DateTimeOffset? SealedAt { get; private set; }
    public DateTimeOffset? UploadUntil { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public DateTimeOffset? InterruptedAt { get; private set; }
    public int Chunks { get; private set; }
    public long Bytes { get; private set; }
    public string? ManifestHash { get; private set; }

    public void RequireOpen(DateTimeOffset now)
    {
        if (now < StartedAt || State == RecordingCaptureState.Interrupted || State == RecordingCaptureState.AwaitingValidation
            || (State == RecordingCaptureState.Capturing && (now >= LeaseUntil || now >= EndsAt))
            || (State == RecordingCaptureState.Closing && (UploadUntil is null || now >= UploadUntil)))
            throw new DomainConflictException("A sessão de gravação foi interrompida ou expirou.");
    }
    public void Renew(DateTimeOffset now)
    {
        RequireOpen(now);
        if (State == RecordingCaptureState.Capturing) LeaseUntil = Minimum(now.AddSeconds(10), EndsAt);
    }
    public void Seal(DateTimeOffset now)
    {
        RequireOpen(now);
        if (State == RecordingCaptureState.Closing) return; // A retry cannot extend the closing window.
        State = RecordingCaptureState.Closing; SealedAt = now.ToUniversalTime();
        UploadUntil = Minimum(now.AddSeconds(20), EndsAt.AddSeconds(20));
    }
    public void Appended(int sequence, long bytes, long maximumBytes, DateTimeOffset now)
    {
        RequireOpen(now);
        if (sequence != Chunks || bytes <= 0 || Bytes + bytes > maximumBytes || Chunks >= 2048)
            throw new DomainConflictException("Confira a sequência ou o limite de tamanho da gravação.");
        Chunks++; Bytes += bytes;
    }
    public void Complete(int chunks, long bytes, string manifest, DateTimeOffset now)
    {
        if (State == RecordingCaptureState.AwaitingValidation)
        {
            if (Chunks != chunks || Bytes != bytes || ManifestHash != manifest) throw new DomainConflictException("Manifesto divergente.");
            return;
        }
        RequireOpen(now);
        if (State != RecordingCaptureState.Closing || Chunks == 0 || Chunks != chunks || Bytes != bytes || manifest.Length != 64)
            throw new DomainConflictException("Pare a captura e aguarde o envio de todos os blocos, inclusive o último.");
        ManifestHash = manifest; CompletedAt = now.ToUniversalTime(); State = RecordingCaptureState.AwaitingValidation;
    }
    public void Interrupt(DateTimeOffset now)
    {
        if (State is RecordingCaptureState.Interrupted or RecordingCaptureState.AwaitingValidation) return;
        State = RecordingCaptureState.Interrupted; InterruptedAt = now.ToUniversalTime();
    }
    private static DateTimeOffset Minimum(DateTimeOffset a, DateTimeOffset b) => a < b ? a.ToUniversalTime() : b.ToUniversalTime();
}

public sealed class AppointmentRecordingChunk
{
    private AppointmentRecordingChunk() { }
    public AppointmentRecordingChunk(Guid captureId, int sequence, long bytes, string hash)
    {
        CaptureId = captureId; Sequence = sequence; Bytes = bytes; Hash = hash;
    }
    public Guid CaptureId { get; private set; }
    public int Sequence { get; private set; }
    public long Bytes { get; private set; }
    public string Hash { get; private set; } = "";
}
