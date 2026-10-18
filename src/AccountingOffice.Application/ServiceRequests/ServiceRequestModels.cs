using AccountingOffice.Domain.ServiceRequests;

namespace AccountingOffice.Application.ServiceRequests;

public sealed record OpenServiceRequestCommand(
    Guid ClientId,
    Guid ContactId,
    ServiceRequestType Type,
    ServiceRequestPriority Priority,
    string Title,
    string Description);

public sealed record TriageServiceRequestCommand(
    Guid ActorId,
    Guid ClientId,
    Guid RequestId,
    ServiceRequestStatus Status,
    ServiceRequestPriority Priority,
    DateOnly? DueDate);

public sealed record ServiceRequestSnapshot(
    Guid Id,
    Guid ClientId,
    Guid CreatedByContactId,
    ServiceRequestType Type,
    ServiceRequestPriority Priority,
    ServiceRequestStatus Status,
    string Title,
    string Description,
    DateOnly? DueDate,
    Guid? AssignedTo,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ClosedAt,
    IReadOnlyCollection<ServiceRequestActivitySnapshot> Activities);

public sealed record ServiceRequestActivitySnapshot(
    Guid Id,
    ServiceRequestActorKind ActorKind,
    Guid ActorId,
    ServiceRequestActivityType Type,
    ServiceRequestStatus? PreviousStatus,
    ServiceRequestStatus CurrentStatus,
    DateTimeOffset OccurredAt);
