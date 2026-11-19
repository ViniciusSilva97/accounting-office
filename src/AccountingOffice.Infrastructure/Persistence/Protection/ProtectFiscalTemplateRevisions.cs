using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace AccountingOffice.Infrastructure.Persistence.Protection;

internal static partial class HistoryProtections
{
    internal static void ProtectFiscalTemplateRevisions(ChangeTracker tracker)
    {
        if (tracker.Entries<FiscalTemplateRevision>()
            .Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("As revisões do catálogo fiscal são registros imutáveis.");
    }
}
