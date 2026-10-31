using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.BusinessFiles;
using AccountingOffice.Domain.Notifications;
using AccountingOffice.Domain.ServiceRequests;

namespace AccountingOffice.Application.Notifications;

public sealed record MarkInternalNotificationReadCommand(Guid ActorId, Guid NotificationId);

public sealed record InternalNotificationSnapshot(
    Guid Id,
    Guid ClientId,
    InternalNotificationType Type,
    Guid ReferenceId,
    string ClientName,
    string Title,
    string TargetPath,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReadAt);

public sealed record PendingServiceRequestSnapshot(
    Guid Id,
    Guid ClientId,
    string ClientName,
    string Title,
    ServiceRequestStatus Status,
    ServiceRequestPriority Priority,
    DateOnly? DueDate,
    bool IsOverdue,
    DateTimeOffset UpdatedAt);

public sealed record PendingDocumentSnapshot(
    Guid Id,
    Guid ClientId,
    string ClientName,
    string Title,
    ClientDocumentCategory Category,
    ClientDocumentStatus Status,
    DateOnly? Competence,
    DateTimeOffset UpdatedAt);

public sealed record PendingBusinessFileSnapshot(
    Guid Id,
    Guid ClientId,
    string ClientName,
    string OriginalFileName,
    BusinessFileStatus Status,
    bool IsStale,
    int AnalysisCount,
    string? LastFailureSummary,
    DateTimeOffset UpdatedAt);

public enum BusinessFileQueueHealth
{
    Normal,
    Attention,
    Stalled,
}

public sealed record OperationsDashboardSnapshot(
    int UnreadNotifications,
    int ActiveRequests,
    int WaitingClientRequests,
    int OverdueRequests,
    int DocumentsToReview,
    int QueuedBusinessFiles,
    int ProcessingBusinessFiles,
    int FailedBusinessFiles,
    int StaleQueuedBusinessFiles,
    int StaleProcessingBusinessFiles,
    DateTimeOffset? OldestQueuedAt,
    BusinessFileQueueHealth BusinessFileQueueHealth,
    IReadOnlyList<InternalNotificationSnapshot> Notifications,
    IReadOnlyList<PendingServiceRequestSnapshot> Requests,
    IReadOnlyList<PendingDocumentSnapshot> Documents,
    IReadOnlyList<PendingBusinessFileSnapshot> BusinessFiles);

