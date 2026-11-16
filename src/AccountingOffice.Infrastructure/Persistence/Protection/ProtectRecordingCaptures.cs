using AccountingOffice.Domain.Appointments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace AccountingOffice.Infrastructure.Persistence.Protection;

internal static partial class HistoryProtections
{
    internal static void ProtectRecordingCaptures(ChangeTracker tracker)
    {
        if (tracker.Entries<AppointmentRecordingChunk>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Os recibos dos blocos são imutáveis.");
        foreach (var entry in tracker.Entries<AppointmentRecordingCapture>())
        {
            if (entry.State == EntityState.Deleted) throw new InvalidOperationException("Preserve o histórico da gravação.");
            if (entry.State != EntityState.Modified) continue;
            var previous = entry.Property(c => c.State).OriginalValue;
            if (previous is RecordingCaptureState.AwaitingValidation or RecordingCaptureState.Interrupted)
                throw new InvalidOperationException("Uma captura encerrada não pode ser alterada.");
            foreach (var name in new[] { nameof(AppointmentRecordingCapture.SealedAt), nameof(AppointmentRecordingCapture.UploadUntil),
                nameof(AppointmentRecordingCapture.CompletedAt), nameof(AppointmentRecordingCapture.InterruptedAt), nameof(AppointmentRecordingCapture.ManifestHash) })
            {
                var property = entry.Property(name);
                if (property.IsModified && property.OriginalValue is not null && !Equals(property.OriginalValue, property.CurrentValue))
                    throw new InvalidOperationException("Os marcos da captura são imutáveis.");
            }
        }
    }
}
