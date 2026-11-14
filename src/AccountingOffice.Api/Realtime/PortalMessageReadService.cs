using System.Security.Claims;
using AccountingOffice.Api.Security;
using AccountingOffice.Application.Support;

namespace AccountingOffice.Api.Realtime;

public sealed class PortalMessageReadService(IPortalMessageReadService service, MessageReadSession session)
{
    public const int MaximumBatchSize = MessageReadLimits.MaximumBatchSize;

    public async Task<IReadOnlyList<Guid>> GetUnreadAsync(ClaimsPrincipal principal, CancellationToken ct) =>
        await service.GetUnreadAsync(await session.PortalAsync(principal), ct);

    public async Task MarkReadAsync(ClaimsPrincipal principal, Guid conversationId, Guid[]? entryIds, CancellationToken ct) =>
        await service.MarkReadAsync(await session.PortalAsync(principal), conversationId, entryIds, ct);
}
