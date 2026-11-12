using AccountingOffice.Domain.Routines;

namespace AccountingOffice.Application.Routines;

public sealed record FiscalRoutineDocument(Guid Id, string Title);
public sealed record FiscalRoutineAssignee(Guid Id, string FullName);
public sealed record FiscalDelayJustificationSnapshot(
    Guid Id, string Reason, DateOnly DueDate, string ActorName, DateTimeOffset RecordedAt);

public sealed record FiscalRoutineOverview(
    FiscalRoutine? Routine,
    IReadOnlyList<FiscalRoutineDocument> Documents,
    IReadOnlyList<FiscalRoutineAssignee> EligibleAssignees,
    string? AssigneeName,
    IReadOnlyList<FiscalPendingItem> PendingItems,
    IReadOnlyList<FiscalDelayJustificationSnapshot> DelayJustifications);

public interface IFiscalRoutineService
{
    Task<FiscalRoutineOverview> GetAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct);

    Task StartAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct);

    Task JustifyDelayAsync(Guid actorId, Guid clientId, DateOnly period, Guid justificationId, string? reason, CancellationToken ct);

    Task PlanAsync(Guid actorId, Guid clientId, DateOnly period, Guid? assigneeId, DateOnly? dueDate, CancellationToken ct);

    Task OpenPendingItemAsync(Guid actorId, Guid clientId, DateOnly period, Guid itemId, string? title, CancellationToken ct);

    Task ResolvePendingItemAsync(Guid actorId, Guid clientId, DateOnly period, Guid itemId, CancellationToken ct);

    Task CompleteAsync(Guid actorId, Guid clientId, DateOnly period, FiscalRoutineStep step, CancellationToken ct);
}
