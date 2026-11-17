using AccountingOffice.Domain.Appointments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace AccountingOffice.Infrastructure.Persistence.Protection;

internal static partial class HistoryProtections
{
    internal static void ProtectRecordingFinalizations(ChangeTracker tracker)
    {
        foreach (var entry in tracker.Entries<RecordingFinalization>())
        {
            if (entry.State == EntityState.Deleted) throw new InvalidOperationException("Preserve o registro do processamento.");
            if (entry.State != EntityState.Modified) continue;
            if (entry.Property(j => j.State).OriginalValue is RecordingFinalizationState.Ready or RecordingFinalizationState.Failed)
                throw new InvalidOperationException("O resultado final é imutável.");
            if (entry.Property(j => j.ReservedBytes).CurrentValue < entry.Property(j => j.ReservedBytes).OriginalValue
                || entry.Property(j => j.Attempts).CurrentValue < entry.Property(j => j.Attempts).OriginalValue)
                throw new InvalidOperationException("Preserve as tentativas e reservas de armazenamento.");
        }
    }
}
