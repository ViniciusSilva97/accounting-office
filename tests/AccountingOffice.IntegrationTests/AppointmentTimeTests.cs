using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Common;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class AppointmentTimeTests
{
    [Fact]
    public void Local_time_is_converted_using_the_office_zone()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
        Assert.Equal(new DateTimeOffset(2026, 11, 16, 13, 30, 0, TimeSpan.Zero),
            AppointmentTime.ParseLocal("2026-11-16T10:30", zone));
        Assert.Throws<DomainValidationException>(() => AppointmentTime.ParseLocal("2026-02-30T10:00", zone));
        Assert.Throws<DomainValidationException>(() => AppointmentTime.ParseLocal("2026-11-16T10:30Z", zone));
        Assert.Throws<DomainValidationException>(() => AppointmentTime.ParseLocal(null, zone));
    }

    [Theory]
    [InlineData("2026-03-08T02:30")]
    [InlineData("2026-11-01T01:30")]
    public void Ambiguous_and_missing_dst_times_are_rejected(string value)
    {
        Assert.Throws<DomainValidationException>(() => AppointmentTime.ParseLocal(value,
            TimeZoneInfo.FindSystemTimeZoneById("America/New_York")));
    }
}
