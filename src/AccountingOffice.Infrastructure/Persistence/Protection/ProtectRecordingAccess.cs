using AccountingOffice.Domain.Appointments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace AccountingOffice.Infrastructure.Persistence.Protection;

internal static partial class HistoryProtections
{
    public static void ProtectRecordingAccess(ChangeTracker tracker)
    {
        foreach (var entry in tracker.Entries<RecordingAccessGrant>())
        {
            if (entry.State == EntityState.Deleted) throw new InvalidOperationException("Concessões fazem parte do histórico da gravação.");
            if (entry.State != EntityState.Modified) continue;
            PreserveOnce(entry.Property(g => g.RevokedAt));
            PreserveOnce(entry.Property(g => g.RevokedByMemberId));
            if ((entry.Entity.RevokedAt is null) != (entry.Entity.RevokedByMemberId is null))
                throw new InvalidOperationException("A revogação exige data e responsável.");
        }
        foreach (var entry in tracker.Entries<RecordingAccessActivity>())
            if (entry.State is EntityState.Deleted or EntityState.Modified)
                throw new InvalidOperationException("O histórico de acesso às gravações é imutável.");
    }
}
