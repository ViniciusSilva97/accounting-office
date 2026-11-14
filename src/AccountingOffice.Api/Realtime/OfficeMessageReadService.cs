using System.Security.Claims;
using AccountingOffice.Api.Security;
using AccountingOffice.Application.Support;

namespace AccountingOffice.Api.Realtime;

public sealed class OfficeMessageReadService(IOfficeMessageReadService service, MessageReadSession session)
{
    public const int MaximumBatchSize = MessageReadLimits.MaximumBatchSize;
    public const int SummaryLimit = 5;

    public async Task<OfficeUnreadMessageSummary> GetSummaryAsync(ClaimsPrincipal principal, CancellationToken ct) =>
        await service.GetSummaryAsync(await session.OfficeAsync(principal), ct);

    public async Task<IReadOnlyList<Guid>> GetUnreadAsync(ClaimsPrincipal principal, Guid clientId, CancellationToken ct) =>
        await service.GetUnreadAsync(await session.OfficeAsync(principal), clientId, ct);

    public async Task MarkReadAsync(ClaimsPrincipal principal, Guid clientId, Guid conversationId,
        Guid[]? entryIds, CancellationToken ct) =>
        await service.MarkReadAsync(await session.OfficeAsync(principal), clientId, conversationId, entryIds, ct);
}
