using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace AccountingOffice.Infrastructure.Persistence.Protection;

internal static partial class HistoryProtections
{
    internal static void ProtectFiscalChecklistRevisions(ChangeTracker tracker)
    {
        if (tracker.Entries<FiscalChecklistRevision>()
            .Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("As revisões do modelo fiscal são registros imutáveis.");
    }
}
