using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Notifications;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Repositories;

public sealed class InternalNotificationRepository(AccountingOfficeDbContext dbContext)
    : IInternalNotificationRepository
{
    public async Task AddRangeAsync(
        IReadOnlyCollection<InternalNotification> notifications,
        CancellationToken cancellationToken)
    {
        if (notifications.Count > 0)
        {
            await dbContext.InternalNotifications.AddRangeAsync(
                notifications,
                cancellationToken);
        }
    }

    public Task<InternalNotification?> GetAsync(
        Guid notificationId,
        CancellationToken cancellationToken) =>
        dbContext.InternalNotifications.SingleOrDefaultAsync(
            notification => notification.Id == notificationId,
            cancellationToken);

    public async Task<IReadOnlyList<InternalNotification>> ListRecentAsync(
        Guid officeId,
        Guid recipientId,
        IReadOnlyCollection<Guid> clientIds,
        int limit,
        CancellationToken cancellationToken) =>
        await dbContext.InternalNotifications.AsNoTracking()
            .Where(notification => notification.OfficeId == officeId
                && notification.RecipientId == recipientId
                && clientIds.Contains(notification.ClientId))
            .OrderBy(notification => notification.ReadAt != null)
            .ThenByDescending(notification => notification.CreatedAt)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public Task<int> CountUnreadAsync(
        Guid officeId,
        Guid recipientId,
        IReadOnlyCollection<Guid> clientIds,
        CancellationToken cancellationToken) =>
        dbContext.InternalNotifications.CountAsync(
            notification => notification.OfficeId == officeId
                && notification.RecipientId == recipientId
                && clientIds.Contains(notification.ClientId)
                && notification.ReadAt == null,
            cancellationToken);
}

