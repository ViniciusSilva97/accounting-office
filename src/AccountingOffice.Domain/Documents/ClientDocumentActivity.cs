using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Documents;

public sealed class ClientDocumentActivity : Entity
{
    private ClientDocumentActivity()
    {
    }

    internal ClientDocumentActivity(
        Guid documentId,
        ClientDocumentActorKind actorKind,
        Guid actorId,
        ClientDocumentActivityType type,
        ClientDocumentStatus previousStatus,
        ClientDocumentStatus currentStatus,
        DateTimeOffset occurredAt)
    {
        DocumentId = documentId;
        ActorKind = actorKind;
        ActorId = actorId;
        Type = type;
        PreviousStatus = previousStatus;
        CurrentStatus = currentStatus;
        OccurredAt = occurredAt;
    }

    public Guid DocumentId { get; private set; }
    public ClientDocumentActorKind ActorKind { get; private set; }
    public Guid ActorId { get; private set; }
    public ClientDocumentActivityType Type { get; private set; }
    public ClientDocumentStatus PreviousStatus { get; private set; }
    public ClientDocumentStatus CurrentStatus { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
}

