using AccountingOffice.Application.Documents;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.ServiceRequests;

namespace AccountingOffice.Application.ServiceRequests;

public sealed record OpenServiceRequestCommand(
    Guid ClientId,
    Guid ContactId,
    ServiceRequestType Type,
    ServiceRequestPriority Priority,
    string Title,
    string Description,
    ServiceRequestKind? Kind = null,
    AdmissionIntakeData? Admission = null);

public sealed record TriageServiceRequestCommand(
    Guid ActorId,
    Guid ClientId,
    Guid RequestId,
    ServiceRequestStatus Status,
    ServiceRequestPriority Priority,
    DateOnly? DueDate);

public sealed record AddPortalRequestCommentCommand(
    Guid ClientId,
    Guid ContactId,
    Guid RequestId,
    string Message);

public sealed record AddOfficeRequestCommentCommand(
    Guid ActorId,
    Guid ClientId,
    Guid RequestId,
    string Message,
    Guid? MentionedTeamMemberId = null);

public sealed record RequestMentionCandidateSnapshot(
    Guid Id,
    string FullName,
    bool CanMention);

public sealed record RecordOfficeApprovalDecisionCommand(
    Guid ActorId,
    Guid ClientId,
    Guid RequestId,
    DateTimeOffset ExpectedApproval,
    bool Approved,
    string ConfirmedBy,
    DateOnly ConfirmedOn,
    OfficeIntakeChannel Channel,
    string? EvidenceReference);

public sealed record RequestServiceRequestApprovalCommand(
    Guid ActorId,
    Guid ClientId,
    Guid RequestId,
    string Message);

public sealed record DecideServiceRequestApprovalCommand(
    Guid ClientId,
    Guid ContactId,
    Guid RequestId,
    bool Approved,
    string? Message);

public sealed record LinkPortalRequestDocumentCommand(
    Guid ClientId,
    Guid ContactId,
    Guid RequestId,
    Guid DocumentId);

public sealed record UploadPortalRequestDocumentCommand(
    Guid ClientId,
    Guid ContactId,
    Guid RequestId,
    string Title,
    ClientDocumentUpload Upload);

public sealed record UnlinkPortalRequestDocumentCommand(
    Guid ClientId,
    Guid ContactId,
    Guid RequestId,
    Guid DocumentId);

public sealed record LinkOfficeRequestDocumentCommand(
    Guid ActorId,
    Guid ClientId,
    Guid RequestId,
    Guid DocumentId,
    ServiceRequestDocumentRole Role);

public sealed record UnlinkOfficeRequestDocumentCommand(
    Guid ActorId,
    Guid ClientId,
    Guid RequestId,
    Guid DocumentId);

public sealed record UploadOfficeRequestDocumentCommand(
    Guid ActorId,
    Guid ClientId,
    Guid RequestId,
    string Title,
    ClientDocumentCategory Category,
    DateOnly? Competence,
    ClientDocumentUpload Upload);

public sealed record UploadOfficeRequestDocumentResult(
    ServiceRequestSnapshot Request,
    ClientDocumentSnapshot Document);

public sealed record ServiceRequestSnapshot(
    Guid Id,
    Guid ClientId,
    Guid? CreatedByContactId,
    ServiceRequestType Type,
    ServiceRequestPriority Priority,
    ServiceRequestStatus Status,
    ServiceRequestApprovalStatus ApprovalStatus,
    string Title,
    string Description,
    DateOnly? DueDate,
    Guid? AssignedTo,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ClosedAt,
    DateTimeOffset? ApprovalRequestedAt,
    DateTimeOffset? ApprovalDecidedAt,
    IReadOnlyCollection<ServiceRequestActivitySnapshot> Activities,
    IReadOnlyCollection<ServiceRequestDocumentLinkSnapshot> DocumentLinks)
{
    public ServiceRequestKind? Kind { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public Guid? CreatedByOfficeMemberId { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public OfficeIntakeChannel? IntakeChannel { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public AdmissionIntakeData? Admission { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public AdmissionChecklistItem AdmissionReviewedItems { get; init; }
}

public sealed record ServiceRequestActivitySnapshot(
    Guid Id,
    ServiceRequestActorKind ActorKind,
    Guid ActorId,
    ServiceRequestActivityType Type,
    ServiceRequestStatus? PreviousStatus,
    ServiceRequestStatus CurrentStatus,
    string? Message,
    DateTimeOffset OccurredAt,
    Guid? RelatedDocumentId,
    Guid? MentionedTeamMemberId)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public Guid? RelatedDocumentVersionId { get; init; }
}

public sealed record ServiceRequestDocumentLinkSnapshot(
    Guid Id,
    Guid DocumentId,
    ServiceRequestDocumentRole Role,
    ServiceRequestActorKind LinkedByKind,
    Guid LinkedByActorId,
    DateTimeOffset LinkedAt,
    ServiceRequestActorKind? UnlinkedByKind,
    Guid? UnlinkedByActorId,
    DateTimeOffset? UnlinkedAt);

