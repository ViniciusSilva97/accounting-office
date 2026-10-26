using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Support;

public sealed class SupportConversationEntry : Entity
{
    private SupportConversationEntry()
    {
    }

    internal SupportConversationEntry(
        Guid conversationId,
        SupportActorKind actorKind,
        Guid actorId,
        SupportConversationEntryType type,
        SupportConversationStatus? previousStatus,
        SupportConversationStatus currentStatus,
        string? message,
        DateTimeOffset occurredAt)
    {
        ConversationId = conversationId;
        ActorKind = actorKind;
        ActorId = actorId;
        Type = type;
        PreviousStatus = previousStatus;
        CurrentStatus = currentStatus;
        Message = message;
        OccurredAt = occurredAt;
    }

    public Guid ConversationId { get; private set; }
    public SupportActorKind ActorKind { get; private set; }
    public Guid ActorId { get; private set; }
    public SupportConversationEntryType Type { get; private set; }
    public SupportConversationStatus? PreviousStatus { get; private set; }
    public SupportConversationStatus CurrentStatus { get; private set; }
    public string? Message { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
}
