using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace AccountingOffice.Infrastructure.Persistence.Protection;

internal static partial class HistoryProtections
{
    internal static void ProtectFiscalAutomationApprovals(ChangeTracker tracker)
    {
        if (tracker.Entries<FiscalAutomationApproval>().Any(row => row.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Preserve as decisões da autorização; registre nova aprovação ou revogação.");
    }
}
