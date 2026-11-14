using AccountingOffice.Domain.Routines;

namespace AccountingOffice.Application.Routines;

public sealed record FiscalChecklistRevisionSnapshot(Guid Id, int Revision, FiscalChecklist Checklist,
    string AuthorName, DateTimeOffset RecordedAt);

public sealed record FiscalChecklistRevisionHistory(TimeZoneInfo TimeZone,
    IReadOnlyList<FiscalChecklistRevisionSnapshot> Revisions);

public interface IFiscalChecklistSettings
{
    Task<FiscalChecklist> ReadAsync(Guid actorId, CancellationToken ct);

    Task<FiscalChecklistRevisionHistory> ReadHistoryAsync(Guid actorId, CancellationToken ct);

    Task UpdateAsync(Guid actorId, FiscalChecklist checklist, CancellationToken ct);
}

