using AccountingOffice.Application.Offices;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Routines;

namespace AccountingOffice.Application.Routines;

public static class FiscalAutomationSchedule
{
    public static DateTimeOffset DueAt(DateOnly period, int day, int hour, int minute, string timezone)
    {
        FiscalAutomationAuthorization.ValidateSchedule(day, hour, minute, 0);
        var zone = OfficeTimeZoneResolver.Resolve(timezone);
        var local = new DateTime(period.Year, period.Month, day, hour, minute, 0, DateTimeKind.Unspecified);
        // DST gaps run at the first valid minute afterwards; folds use the earlier UTC occurrence.
        var limit = local.AddHours(3);
        while (zone.IsInvalidTime(local) && local < limit) local = local.AddMinutes(1);
        if (zone.IsInvalidTime(local)) throw new DomainValidationException("Horário inexistente no fuso do escritório.");
        var offset = zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }
    public static DateTimeOffset DueAt(DateOnly period, FiscalAutomationAuthorization authorization) =>
        DueAt(period, authorization.Day, authorization.Hour, authorization.Minute, authorization.Timezone);
}
