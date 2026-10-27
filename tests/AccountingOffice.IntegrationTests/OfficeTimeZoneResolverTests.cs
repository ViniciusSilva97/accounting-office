using AccountingOffice.Application.Offices;
using AccountingOffice.Domain.Common;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class OfficeTimeZoneResolverTests
{
    [Fact]
    public void Utc_timestamp_is_formatted_in_configured_office_timezone()
    {
        var timezone = OfficeTimeZoneResolver.Resolve("America/Sao_Paulo");
        var timestamp = new DateTimeOffset(2026, 10, 22, 21, 44, 0, TimeSpan.Zero);

        var formatted = OfficeTimeZoneResolver.Format(timestamp, timezone);

        Assert.Equal("22/10/2026 18:44", formatted);
    }

    [Fact]
    public void Invalid_timezone_is_rejected_with_domain_message()
    {
        var exception = Assert.Throws<DomainValidationException>(
            () => OfficeTimeZoneResolver.Resolve("Fuso/Inexistente"));

        Assert.Equal("O fuso horário do escritório é inválido.", exception.Message);
    }
}

