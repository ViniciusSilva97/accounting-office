using System.Globalization;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.Appointments;

public static class AppointmentTime
{
    public static DateTimeOffset ParseLocal(string? value, TimeZoneInfo zone)
    {
        if (!DateTime.TryParseExact(value, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var parsed))
            throw new DomainValidationException("Informe uma data e um horário válidos.");
        var local = DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local) || zone.IsAmbiguousTime(local))
            throw new DomainValidationException("Esse horário é inexistente ou ambíguo no fuso do escritório. Escolha outro horário.");
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone));
    }
}
