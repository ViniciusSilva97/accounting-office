using AccountingOffice.Application.Routines;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class FiscalAutomationScheduleTests
{
    [Theory]
    [InlineData(2026, 3, 8, 2, 30, "America/New_York", "2026-03-08T07:00:00+00:00")]
    [InlineData(2026, 11, 1, 1, 30, "America/New_York", "2026-11-01T05:30:00+00:00")]
    [InlineData(2026, 1, 1, 9, 0, "Pacific/Kiritimati", "2025-12-31T19:00:00+00:00")]
    [InlineData(2026, 11, 21, 9, 0, "America/Sao_Paulo", "2026-11-21T12:00:00+00:00")]
    public void Monthly_schedule_respects_timezone_gaps_folds_and_calendar(int year, int month, int day, int hour, int minute, string zone, string expected)
    {
        Assert.Equal(DateTimeOffset.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            FiscalAutomationSchedule.DueAt(new(year, month, 1), day, hour, minute, zone));
    }
}
