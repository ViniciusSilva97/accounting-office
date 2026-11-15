using AccountingOffice.Domain.Appointments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace AccountingOffice.Infrastructure.Persistence.Protection;

internal static partial class HistoryProtections
{
    internal static void ProtectAppointmentParticipants(ChangeTracker tracker)
    {
        if (tracker.Entries<AppointmentParticipantActivity>().Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("O histórico dos participantes deve ser preservado.");
        if (tracker.Entries<AppointmentParticipant>().Any(entry => entry.State == EntityState.Deleted
            || entry.State == EntityState.Modified && (
                entry.OriginalValues.GetValue<DateTimeOffset?>(nameof(AppointmentParticipant.RevokedAt)) is not null
                || entry.OriginalValues.GetValue<DateTimeOffset?>(nameof(AppointmentParticipant.AcceptedAt)) is not null
                    && entry.Property(nameof(AppointmentParticipant.AcceptedAt)).IsModified
                || entry.OriginalValues.GetValue<DateTimeOffset?>(nameof(AppointmentParticipant.AdmittedAt)) is not null
                    && (entry.Property(nameof(AppointmentParticipant.AdmittedAt)).IsModified || entry.Property(nameof(AppointmentParticipant.AdmittedById)).IsModified))))
            throw new InvalidOperationException("Os marcos do convite devem ser preservados.");
    }
}
