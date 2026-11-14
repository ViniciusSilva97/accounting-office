using AccountingOffice.Domain.ServiceRequests;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Protection;

internal static partial class HistoryProtections
{
    internal static void ProtectServiceRequestActivities(ChangeTracker tracker)
    {
        var invalidEntry = tracker.Entries<ServiceRequestActivity>()
            .FirstOrDefault(entry => entry.State is EntityState.Modified or EntityState.Deleted);

        if (invalidEntry is not null)
        {
            throw new InvalidOperationException(
                "O histórico de solicitações não pode ser alterado ou excluído.");
        }
    }
}
