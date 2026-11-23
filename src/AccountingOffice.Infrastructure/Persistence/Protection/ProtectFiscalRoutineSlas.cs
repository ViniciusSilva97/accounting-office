using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace AccountingOffice.Infrastructure.Persistence.Protection;

internal static partial class HistoryProtections
{
    internal static void ProtectFiscalRoutineSlas(ChangeTracker tracker)
    {
        foreach (var entry in tracker.Entries<FiscalRoutineSla>())
            if (entry.State == EntityState.Deleted || entry.State == EntityState.Modified
                && entry.OriginalValues.GetValue<DateTimeOffset?>(nameof(FiscalRoutineSla.ReleasedAt)).HasValue)
                throw new InvalidOperationException("Preserve o compromisso e o resultado do SLA fiscal.");
    }
}
