using AccountingOffice.Domain.Appointments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace AccountingOffice.Infrastructure.Persistence.Protection;

internal static partial class HistoryProtections
{
    internal static void ProtectAppointments(ChangeTracker tracker)
    {
        if (tracker.Entries<AppointmentActivity>().Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("O histórico do agendamento deve ser preservado.");
        var invalid = tracker.Entries<Appointment>().Any(entry => entry.State == EntityState.Deleted
            || entry.State == EntityState.Modified && (
                entry.OriginalValues.GetValue<AppointmentStatus>(nameof(Appointment.Status)) == AppointmentStatus.Cancelled
                || entry.OriginalValues.GetValue<DateTimeOffset?>(nameof(Appointment.FinishedAt)) is not null
                || entry.OriginalValues.GetValue<DateTimeOffset?>(nameof(Appointment.ArrivedAt)) is not null
                    && entry.Property(nameof(Appointment.ArrivedAt)).IsModified
                || entry.OriginalValues.GetValue<DateTimeOffset?>(nameof(Appointment.AdmittedAt)) is not null
                    && (entry.Property(nameof(Appointment.AdmittedAt)).IsModified || entry.Property(nameof(Appointment.AdmittedById)).IsModified)
                || entry.OriginalValues.GetValue<AppointmentStatus>(nameof(Appointment.Status)) == AppointmentStatus.Confirmed
                && entry.Properties.Any(property => property.IsModified && property.Metadata.Name
                    is nameof(Appointment.AssigneeId) or nameof(Appointment.ConfirmedById) or nameof(Appointment.ConfirmedAt))));
        if (invalid) throw new InvalidOperationException("O histórico do agendamento deve ser preservado.");
    }
}

