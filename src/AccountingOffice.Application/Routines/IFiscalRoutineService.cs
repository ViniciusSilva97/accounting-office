using AccountingOffice.Domain.Routines;
using AccountingOffice.Domain.ServiceRequests;

namespace AccountingOffice.Application.Routines;

public sealed record FiscalRoutineDocument(Guid Id, string Title);
public sealed record FiscalRoutineAssignee(Guid Id, string FullName);
public sealed record FiscalRoutineGenerationClient(Guid Id, string Name, bool AlreadyStarted);
public sealed record FiscalRoutineGenerationPreview(DateOnly Period, IReadOnlyList<FiscalRoutineGenerationClient> Clients,
    FiscalRoutineModelPreview? Model = null);
public sealed record FiscalRoutineGenerationResult(int Created, int AlreadyStarted);

public sealed record FiscalDelayJustificationSnapshot(
    Guid Id, string Reason, DateOnly DueDate, string ActorName, DateTimeOffset RecordedAt);

public sealed record FiscalDeliveryOption(Guid DocumentId, Guid VersionId, int VersionNumber, string Title);
public sealed record FiscalDeliverySnapshot(FiscalDelivery Delivery, FiscalDeliveryOption Document, string RecordedBy);
public sealed record FiscalDeliveryOverview(IReadOnlyList<FiscalDeliveryOption> Options, IReadOnlyList<FiscalDeliverySnapshot> Entries);
public sealed record RecordFiscalDeliveryCommand(Guid ActorId, Guid ClientId, DateOnly Period, Guid VersionId,
    string? Recipient, DateOnly DeliveredOn, OfficeIntakeChannel Channel, string? Reference);

public sealed record FiscalRoutineOverview(
    FiscalRoutine? Routine,
    IReadOnlyList<FiscalRoutineDocument> Documents,
    IReadOnlyList<FiscalRoutineAssignee> EligibleAssignees,
    string? AssigneeName,
    IReadOnlyList<FiscalPendingItem> PendingItems,
    IReadOnlyList<FiscalDelayJustificationSnapshot> DelayJustifications,
    string? ReviewerName,
    int? ChecklistRevision = null,
    FiscalRoutineTemplateOrigin? TemplateOrigin = null)
{
    public FiscalDeliveryOverview? Delivery { get; init; }
}

public interface IFiscalRoutineService
{
    Task<FiscalRoutineOverview> GetAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct);

    Task StartAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct);

    Task<FiscalRoutineModelPreview> PreviewStartAsync(Guid actorId, Guid clientId, DateOnly period,
        Guid? templateId, string? filter, CancellationToken ct);

    Task StartAsync(Guid actorId, Guid clientId, DateOnly period, FiscalRoutineModelSelection selection, CancellationToken ct);

    Task<FiscalRoutineGenerationPreview> PreviewGenerationAsync(Guid actorId, DateOnly? period, CancellationToken ct);

    Task<FiscalRoutineGenerationPreview> PreviewGenerationAsync(Guid actorId, DateOnly? period,
        Guid? templateId, string? filter, CancellationToken ct);

    Task<FiscalRoutineGenerationResult> GenerateAsync(Guid actorId, DateOnly period, IReadOnlyCollection<Guid> clientIds, CancellationToken ct);

    Task<FiscalRoutineGenerationResult> GenerateAsync(Guid actorId, DateOnly period, IReadOnlyCollection<Guid> clientIds,
        FiscalRoutineModelSelection selection, CancellationToken ct);

    Task JustifyDelayAsync(Guid actorId, Guid clientId, DateOnly period, Guid justificationId, string? reason, CancellationToken ct);

    Task PlanAsync(Guid actorId, Guid clientId, DateOnly period, Guid? assigneeId, DateOnly? dueDate, CancellationToken ct);

    Task AssignReviewerAsync(Guid actorId, Guid clientId, DateOnly period, Guid? reviewerId, CancellationToken ct);

    Task OpenPendingItemAsync(Guid actorId, Guid clientId, DateOnly period, Guid itemId, string? title, CancellationToken ct);

    Task ResolvePendingItemAsync(Guid actorId, Guid clientId, DateOnly period, Guid itemId, CancellationToken ct);

    Task CompleteAsync(Guid actorId, Guid clientId, DateOnly period, FiscalRoutineStep step, CancellationToken ct);

    Task RecordExternalProcessingAsync(Guid actorId, Guid clientId, DateOnly period, string? reference, CancellationToken ct);

    Task RecordDeliveryAsync(RecordFiscalDeliveryCommand command, CancellationToken ct);
}


