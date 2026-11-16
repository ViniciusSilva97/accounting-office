using AccountingOffice.Domain.Appointments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace AccountingOffice.Infrastructure.Persistence.Protection;

internal static partial class HistoryProtections
{
    public static void ProtectRecordingConsents(ChangeTracker tracker)
    {
        foreach (var entry in tracker.Entries<AppointmentRecordingConsent>())
        {
            if (entry.State == EntityState.Deleted) throw new InvalidOperationException("Pedidos de gravação fazem parte do histórico.");
            if (entry.State != EntityState.Modified) continue;
            foreach (var name in new[] { nameof(AppointmentRecordingConsent.ConfirmedAt), nameof(AppointmentRecordingConsent.CancelledAt),
                nameof(AppointmentRecordingConsent.Cancellation), nameof(AppointmentRecordingConsent.CancelledMemberId), nameof(AppointmentRecordingConsent.CancelledContactId) })
                PreserveOnce(entry.Property(name));
            var previous = entry.Property(row => row.State).OriginalValue;
            if ((previous == RecordingConsentState.Cancelled && entry.Entity.State != previous)
                || (previous == RecordingConsentState.Confirmed && entry.Entity.State == RecordingConsentState.Pending))
                throw new InvalidOperationException("Um pedido encerrado não pode ser reaberto.");
        }
        foreach (var entry in tracker.Entries<AppointmentRecordingConfirmation>())
        {
            if (entry.State == EntityState.Deleted) throw new InvalidOperationException("Confirmações fazem parte do histórico.");
            if (entry.State == EntityState.Modified) PreserveOnce(entry.Property(row => row.ConfirmedAt));
        }
    }

    private static void PreserveOnce(PropertyEntry entry)
    {
        if (entry.IsModified && entry.OriginalValue is not null && !Equals(entry.OriginalValue, entry.CurrentValue))
            throw new InvalidOperationException("O marco da confirmação não pode ser alterado.");
    }
}
