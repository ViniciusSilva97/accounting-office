using AccountingOffice.Domain.Documents;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Protection;

internal static partial class HistoryProtections
{
    internal static void ProtectClientDocumentHistory(ChangeTracker tracker)
    {
        var invalidVersion = tracker.Entries<ClientDocumentVersion>()
            .FirstOrDefault(entry => entry.State is EntityState.Modified or EntityState.Deleted);
        var invalidActivity = tracker.Entries<ClientDocumentActivity>()
            .FirstOrDefault(entry => entry.State is EntityState.Modified or EntityState.Deleted);
        if (invalidVersion is not null || invalidActivity is not null)
        {
            throw new InvalidOperationException(
                "Versões e histórico de documentos não podem ser alterados ou excluídos.");
        }
    }
}
