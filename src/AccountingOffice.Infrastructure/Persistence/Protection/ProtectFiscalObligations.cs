using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace AccountingOffice.Infrastructure.Persistence.Protection;

internal static partial class HistoryProtections
{
    internal static void ProtectFiscalObligations(ChangeTracker tracker)
    {
        if (tracker.Entries<FiscalObligation>().Any(x => x.State == EntityState.Deleted))
            throw new InvalidOperationException("Preserve o calendário e seu histórico; use cancelamento.");
    }
}
