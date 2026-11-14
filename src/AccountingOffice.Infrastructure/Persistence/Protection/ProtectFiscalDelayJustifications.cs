using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Protection;

internal static partial class HistoryProtections
{
    internal static void ProtectFiscalDelayJustifications(ChangeTracker tracker)
    {
        if (tracker.Entries<FiscalDelayJustification>()
            .Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("As justificativas de atraso são registros imutáveis.");
    }
}
