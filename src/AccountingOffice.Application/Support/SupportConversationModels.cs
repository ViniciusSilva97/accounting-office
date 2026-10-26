using AccountingOffice.Domain.Support;

namespace AccountingOffice.Application.Support;

public sealed record OpenSupportConversationCommand(
    Guid ClientId,
    Guid ContactId,
    string Subject,
    string Message,
    Guid? RelatedServiceRequestId,
    Guid? RelatedDocumentId);

public sealed record AddPortalSupportMessageCommand(
    Guid ClientId,
    Guid ContactId,
    Guid ConversationId,
    string Message);

public sealed record AddOfficeSupportMessageCommand(
    Guid ActorId,
    Guid ClientId,
    Guid ConversationId,
    string Message);

public sealed record SetSupportConversationClosedCommand(
    Guid ActorId,
    Guid ClientId,
    Guid ConversationId,
    bool Closed);

public sealed record SupportConversationSnapshot(
    Guid Id,
    Guid ClientId,
    Guid CreatedByContactId,
    string Subject,
    SupportConversationStatus Status,
    Guid? RelatedServiceRequestId,
    Guid? RelatedDocumentId,
    Guid? AssignedToMemberId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ClosedAt,
    IReadOnlyCollection<SupportConversationEntrySnapshot> Entries);

public sealed record SupportConversationEntrySnapshot(
    Guid Id,
    SupportActorKind ActorKind,
    Guid ActorId,
    SupportConversationEntryType Type,
    SupportConversationStatus? PreviousStatus,
    SupportConversationStatus CurrentStatus,
    string? Message,
    DateTimeOffset OccurredAt);

public static class SupportConversationSnapshotFactory
{
    public static SupportConversationSnapshot Create(SupportConversation conversation) =>
        new(
            conversation.Id,
            conversation.ClientId,
            conversation.CreatedByContactId,
            conversation.Subject,
            conversation.Status,
            conversation.RelatedServiceRequestId,
            conversation.RelatedDocumentId,
            conversation.AssignedToMemberId,
            conversation.CreatedAt,
            conversation.UpdatedAt,
            conversation.ClosedAt,
            conversation.Entries
                .OrderBy(entry => entry.OccurredAt)
                .Select(entry => new SupportConversationEntrySnapshot(
                    entry.Id,
                    entry.ActorKind,
                    entry.ActorId,
                    entry.Type,
                    entry.PreviousStatus,
                    entry.CurrentStatus,
                    entry.Message,
                    entry.OccurredAt))
                .ToArray());
}
