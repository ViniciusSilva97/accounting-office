using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace AccountingOffice.Infrastructure.Persistence.Protection;

internal static partial class HistoryProtections
{
    internal static void ProtectFiscalAutomation(ChangeTracker tracker)
    {
        if (tracker.Entries<FiscalAutomationAuthorization>().Any(x => x.State is EntityState.Modified or EntityState.Deleted)
            || tracker.Entries<FiscalAutomationAttempt>().Any(x => x.State is EntityState.Modified or EntityState.Deleted)
            || tracker.Entries<FiscalAutomationRun>().Any(x => x.State is EntityState.Modified or EntityState.Deleted)
            || tracker.Entries<FiscalAutomationPolicy>().Any(x => x.State == EntityState.Deleted))
            throw new InvalidOperationException("Preserve autorizações, tentativas e recibos da automação; use pausa e nova autorização.");
    }
}
