using AccountingOffice.Domain.Routines;

namespace AccountingOffice.Application.Routines;

public sealed record FiscalSlaSnapshot(int Version, DateTimeOffset DueAt, string TimezoneId,
    bool IsCancelled, DateTimeOffset? ReleasedAt, Guid? ReleasedById);
public sealed record FiscalSlaAudit(FiscalSlaSnapshot? Before, FiscalSlaSnapshot After, string Reason);
public sealed record FiscalSlaHistory(DateTimeOffset OccurredAt, string ActorName, FiscalSlaAudit Change);
public sealed record FiscalSlaDetail(string ClientName, string CurrentTimezoneId, TimeZoneInfo TimeZone,
    FiscalRoutineSla? Sla, FiscalSlaStatus? Status, bool CanWrite, IReadOnlyList<FiscalSlaHistory> History);

public interface IFiscalRoutineSlaService
{
    Task<FiscalSlaDetail> ReadSlaAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct);
    Task PlanSlaAsync(Guid actorId, Guid clientId, DateOnly period, int version,
        string localDeadline, string expectedTimezoneId, string reason, CancellationToken ct);
    Task CancelSlaAsync(Guid actorId, Guid clientId, DateOnly period, int version, string reason, CancellationToken ct);
}
