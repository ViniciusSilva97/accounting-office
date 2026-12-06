namespace AccountingOffice.Domain.ServiceRequests;

public sealed record OpenServiceRequestData(
    ServiceRequestType Type,
    ServiceRequestPriority Priority,
    string Title,
    string Description,
    ServiceRequestKind? Kind = null,
    AdmissionIntakeData? Admission = null);

public sealed record AdmissionIntakeData(
    string WorkerName,
    string JobTitle,
    DateOnly ExpectedStartDate);

public sealed record TriageServiceRequestData(
    ServiceRequestStatus Status,
    ServiceRequestPriority Priority,
    DateOnly? DueDate);
