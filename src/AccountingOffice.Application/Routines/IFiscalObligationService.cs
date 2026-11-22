using AccountingOffice.Domain.Routines;

namespace AccountingOffice.Application.Routines;

public sealed record FiscalObligationDraft(Guid Id, int Version, DateOnly Period, string Title,
    DateOnly DueDate, Guid? AssigneeId, string? Reference, string? Reason);
public sealed record FiscalObligationSnapshot(int Version, string Title, DateOnly Period, DateOnly DueDate,
    Guid? AssigneeId, string Reference, FiscalObligationStatus Status);
public sealed record FiscalObligationAudit(FiscalObligationSnapshot? Before, FiscalObligationSnapshot After, string Reason);
public sealed record FiscalObligationHistory(DateTimeOffset OccurredAt, string ActorName, FiscalObligationAudit? Change);
public sealed record FiscalObligationDetail(string ClientName, TimeZoneInfo TimeZone, FiscalObligation? Obligation,
    bool CanWrite, IReadOnlyList<FiscalRoutineAssignee> Assignees, IReadOnlyDictionary<Guid,string> Names,
    IReadOnlyList<FiscalObligationHistory> History);
public sealed record FiscalObligationRow(Guid Id, Guid ClientId, string ClientName, string Title,
    DateOnly Period, DateOnly DueDate, FiscalObligationStatus Status, string? AssigneeName, bool Overdue);
public sealed record FiscalObligationCalendar(DateOnly Month, DateOnly Today, Guid? ClientId, string? ClientName,
    bool CanWrite, IReadOnlyList<FiscalObligationRow> Rows, int Page, bool HasNext);

public interface IFiscalObligationService
{
    Task<FiscalObligationCalendar> CalendarAsync(Guid actorId, DateOnly? month, Guid? clientId,
        bool pendingOnly, FiscalResponsibility responsibility, int page, CancellationToken ct);
    Task<FiscalObligationDetail> ReadAsync(Guid actorId, Guid clientId, Guid? id, CancellationToken ct);
    Task SaveAsync(Guid actorId, Guid clientId, FiscalObligationDraft draft, CancellationToken ct);
    Task TransitionAsync(Guid actorId, Guid clientId, Guid id, int version, FiscalObligationStatus status,
        string reason, CancellationToken ct);
}
