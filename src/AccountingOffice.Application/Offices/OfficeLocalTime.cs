using System.Globalization;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.Offices;

public static class OfficeLocalTime
{
    public static DateTimeOffset ParseMinute(string? value, TimeZoneInfo zone)
    {
        if (!DateTime.TryParseExact(value, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var parsed))
            throw new DomainValidationException("Informe data e hora válidas para o compromisso.");
        var local = DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local) || zone.IsAmbiguousTime(local))
            throw new DomainValidationException("Horário inexistente ou ambíguo no fuso do escritório. Escolha outro horário.");
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone));
    }
}
