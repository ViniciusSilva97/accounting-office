namespace AccountingOffice.Domain.ServiceRequests;

public sealed record OpenServiceRequestData(
    ServiceRequestType Type,
    ServiceRequestPriority Priority,
    string Title,
    string Description,
    ServiceRequestKind? Kind = null);

public sealed record TriageServiceRequestData(
    ServiceRequestStatus Status,
    ServiceRequestPriority Priority,
    DateOnly? DueDate);
