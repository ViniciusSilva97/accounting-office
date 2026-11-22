using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace AccountingOffice.Infrastructure.Persistence.Protection;

internal static partial class HistoryProtections
{
    internal static void ProtectFiscalRoutineDependencies(ChangeTracker tracker)
    {
        foreach (var entry in tracker.Entries<FiscalRoutineDependency>())
        {
            if (entry.State == EntityState.Deleted || entry.State == EntityState.Modified
                && entry.OriginalValues.GetValue<DateTimeOffset?>(nameof(FiscalRoutineDependency.CancelledAt)).HasValue)
                throw new InvalidOperationException("Preserve as dependências e os cancelamentos registrados.");
        }
    }
}
