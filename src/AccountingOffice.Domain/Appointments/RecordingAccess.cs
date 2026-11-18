using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Appointments;

public sealed class RecordingAccessGrant : Entity
{
    private RecordingAccessGrant() { }
    public RecordingAccessGrant(RecordingFinalization recording, Guid contactId, Guid memberId,
        bool canWatch, bool canDownload, DateTimeOffset now)
    {
        if (recording.State != RecordingFinalizationState.Ready || contactId == Guid.Empty
            || memberId == Guid.Empty || (!canWatch && !canDownload) || now < recording.FinishedAt)
            throw new DomainValidationException("Confira a gravação, o contato e as permissões selecionadas.");
        RecordingId = recording.Id; ClientId = recording.ClientId; ContactId = contactId; GrantedByMemberId = memberId;
        CanWatch = canWatch; CanDownload = canDownload; GrantedAt = now.ToUniversalTime();
    }
    public Guid RecordingId { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid ContactId { get; private set; }
    public Guid GrantedByMemberId { get; private set; }
    public bool CanWatch { get; private set; }
    public bool CanDownload { get; private set; }
    public DateTimeOffset GrantedAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public Guid? RevokedByMemberId { get; private set; }

    public void Revoke(Guid memberId, DateTimeOffset now)
    {
        if (memberId == Guid.Empty || now < GrantedAt)
            throw new DomainValidationException("A revogação exige um responsável e uma data válida.");
        if (RevokedAt is not null) return;
        RevokedAt = now.ToUniversalTime(); RevokedByMemberId = memberId;
    }
}

public enum RecordingAccessActivityType { Granted, Revoked, PlaybackRequested, DownloadRequested }

// Requests are audited, not successful playback or completion of an external download.
public sealed class RecordingAccessActivity : Entity
{
    private RecordingAccessActivity() { }
    public RecordingAccessActivity(Guid recordingId, Guid? memberId, Guid? contactId,
        RecordingAccessActivityType type, DateTimeOffset now, Guid? grantId = null)
    {
        if (recordingId == Guid.Empty || (memberId is null) == (contactId is null)
            || memberId == Guid.Empty || contactId == Guid.Empty || !Enum.IsDefined(type)
            || (type is RecordingAccessActivityType.Granted or RecordingAccessActivityType.Revoked
                && (memberId is null || grantId is null || grantId == Guid.Empty)))
            throw new DomainValidationException("Registro de acesso à gravação inválido.");
        RecordingId = recordingId; MemberId = memberId; ContactId = contactId;
        Type = type; OccurredAt = now.ToUniversalTime(); GrantId = grantId;
    }
    public Guid RecordingId { get; private set; }
    public Guid? MemberId { get; private set; }
    public Guid? ContactId { get; private set; }
    public RecordingAccessActivityType Type { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
    public Guid? GrantId { get; private set; }
}
