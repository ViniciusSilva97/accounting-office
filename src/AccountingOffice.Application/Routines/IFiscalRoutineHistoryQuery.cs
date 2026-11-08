namespace AccountingOffice.Application.Routines;

public sealed record FiscalRoutineHistoryEntry(
    DateTimeOffset OccurredAt,
    string ActorName,
    string Description,
    string? Detail);

public sealed record FiscalRoutineHistory(
    string ClientName,
    TimeZoneInfo TimeZone,
    IReadOnlyList<FiscalRoutineHistoryEntry> Entries);

public interface IFiscalRoutineHistoryQuery
{
    Task<FiscalRoutineHistory> ReadAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct);
}
