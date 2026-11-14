namespace AccountingOffice.Application.Routines;

public sealed record FiscalRoutineEvidenceCandidate(Guid DocumentId, string Title, Guid VersionId, int VersionNumber);
public sealed record FiscalRoutineEvidenceSnapshot(Guid Id, Guid DocumentId, string Title, Guid VersionId,
    int VersionNumber, string ActorName, DateTimeOffset RecordedAt, string? RemovedByName,
    DateTimeOffset? RemovedAt, bool MatchesCurrentClassification);
public sealed record FiscalRoutineEvidenceOverview(bool HasRoutine, bool IsComplete,
    IReadOnlyList<FiscalRoutineEvidenceCandidate> Candidates, IReadOnlyList<FiscalRoutineEvidenceSnapshot> Entries);

public interface IFiscalRoutineEvidenceService
{
    Task<FiscalRoutineEvidenceOverview> GetAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct);
    Task RecordAsync(Guid actorId, Guid clientId, DateOnly period, Guid evidenceId, Guid versionId, CancellationToken ct);
    Task WithdrawAsync(Guid actorId, Guid clientId, DateOnly period, Guid evidenceId, CancellationToken ct);
}

