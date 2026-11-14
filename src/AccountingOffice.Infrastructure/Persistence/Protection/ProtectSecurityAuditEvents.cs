using AccountingOffice.Domain.Audit;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Protection;

internal static partial class HistoryProtections
{
    internal static void ProtectSecurityAuditEvents(ChangeTracker tracker)
    {
        var invalidEntry = tracker.Entries<SecurityAuditEvent>()
            .FirstOrDefault(entry => entry.State is EntityState.Modified or EntityState.Deleted);

        if (invalidEntry is not null)
        {
            throw new InvalidOperationException(
                "Eventos de segurança não podem ser alterados ou excluídos.");
        }
    }
}
