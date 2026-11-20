using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace AccountingOffice.Infrastructure.Persistence.Protection;

internal static partial class HistoryProtections
{
    internal static void ProtectFiscalRecurrenceRuns(ChangeTracker tracker)
    {
        if (tracker.Entries<FiscalRecurrenceRun>().Any(row => row.State is EntityState.Modified or EntityState.Deleted)
            || tracker.Entries<FiscalRecurrence>().Any(row => row.State == EntityState.Deleted))
            throw new InvalidOperationException("Preserve a configuração e os recibos da recorrência; use pausa e nova configuração.");
    }
}
