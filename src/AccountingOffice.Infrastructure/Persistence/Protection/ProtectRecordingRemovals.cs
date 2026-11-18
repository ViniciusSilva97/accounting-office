using AccountingOffice.Domain.Appointments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace AccountingOffice.Infrastructure.Persistence.Protection;

internal static partial class HistoryProtections
{
    public static void ProtectRecordingRemovals(ChangeTracker tracker)
    {
        foreach (var entry in tracker.Entries<RecordingRemoval>())
        {
            if (entry.State == EntityState.Deleted) throw new InvalidOperationException("Preserve a auditoria de remoção de gravações.");
            if (entry.State != EntityState.Modified) continue;
            if (entry.Property(r => r.RemovedAt).OriginalValue is not null)
                throw new InvalidOperationException("Uma remoção concluída não pode ser alterada.");
            if (entry.Entity.Attempts < entry.Property(r => r.Attempts).OriginalValue)
                throw new InvalidOperationException("Preserve as tentativas de limpeza.");
        }
    }
}
