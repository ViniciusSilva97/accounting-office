using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.ServiceRequests;

public sealed class ServiceRequestActivity : Entity
{
    private ServiceRequestActivity()
    {
    }

    internal ServiceRequestActivity(
        Guid requestId,
        ServiceRequestActorKind actorKind,
        Guid actorId,
        ServiceRequestActivityType type,
        ServiceRequestStatus? previousStatus,
        ServiceRequestStatus currentStatus,
        string? message,
        DateTimeOffset occurredAt,
        Guid? relatedDocumentId = null,
        Guid? mentionedTeamMemberId = null,
        Guid? relatedDocumentVersionId = null)
    {
        RequestId = requestId;
        ActorKind = actorKind;
        ActorId = actorId;
        Type = type;
        PreviousStatus = previousStatus;
        CurrentStatus = currentStatus;
        Message = message;
        OccurredAt = occurredAt;
        RelatedDocumentId = relatedDocumentId;
        RelatedDocumentVersionId = relatedDocumentVersionId;
        MentionedTeamMemberId = mentionedTeamMemberId;
    }

    public Guid RequestId { get; private set; }
    public ServiceRequestActorKind ActorKind { get; private set; }
    public Guid ActorId { get; private set; }
    public ServiceRequestActivityType Type { get; private set; }
    public ServiceRequestStatus? PreviousStatus { get; private set; }
    public ServiceRequestStatus CurrentStatus { get; private set; }
    public string? Message { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
    public Guid? RelatedDocumentId { get; private set; }
    public Guid? RelatedDocumentVersionId { get; private set; }
    public Guid? MentionedTeamMemberId { get; private set; }
}

