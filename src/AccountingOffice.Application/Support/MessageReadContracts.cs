using AccountingOffice.Domain.Identity;

namespace AccountingOffice.Application.Support;

public sealed record OfficeUnreadConversation(
    Guid ConversationId, Guid ClientId, string ClientName, string Subject, int Unread, DateTimeOffset LatestMessageAt);

public sealed record OfficeUnreadMessageSummary(int TotalMessages, IReadOnlyList<OfficeUnreadConversation> Conversations);

public sealed record OfficeMessageReadActor(Guid UserId, Guid OfficeId, Guid TeamMemberId, TeamRole Role);
public sealed record PortalMessageReadActor(Guid UserId, Guid OfficeId, Guid ClientId, Guid ClientContactId);
public static class MessageReadLimits { public const int MaximumBatchSize = 200; }

public interface IOfficeMessageReadService
{
    Task<OfficeUnreadMessageSummary> GetSummaryAsync(OfficeMessageReadActor actor, CancellationToken ct);
    Task<IReadOnlyList<Guid>> GetUnreadAsync(OfficeMessageReadActor actor, Guid clientId, CancellationToken ct);
    Task MarkReadAsync(OfficeMessageReadActor actor, Guid clientId, Guid conversationId, Guid[]? entryIds, CancellationToken ct);
}

public interface IPortalMessageReadService
{
    Task<IReadOnlyList<Guid>> GetUnreadAsync(PortalMessageReadActor actor, CancellationToken ct);
    Task MarkReadAsync(PortalMessageReadActor actor, Guid conversationId, Guid[]? entryIds, CancellationToken ct);
}
