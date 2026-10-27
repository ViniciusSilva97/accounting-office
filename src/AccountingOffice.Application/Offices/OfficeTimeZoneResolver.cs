using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.Offices;

public sealed class OfficeTimeZoneResolver(
    IClientRepository clients,
    IOfficeRepository offices)
{
    public async Task<TimeZoneInfo> ResolveForClientAsync(
        Guid clientId,
        CancellationToken cancellationToken)
    {
        var client = await clients.GetAsync(clientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        var office = await offices.GetAsync(client.OfficeId, cancellationToken)
            ?? throw new DomainNotFoundException("Escritório não encontrado.");
        return Resolve(office.Timezone);
    }

    public static TimeZoneInfo Resolve(string timezone)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timezone);
        }
        catch (TimeZoneNotFoundException)
        {
            throw new DomainValidationException("O fuso horário do escritório é inválido.");
        }
        catch (InvalidTimeZoneException)
        {
            throw new DomainValidationException("O fuso horário do escritório é inválido.");
        }
    }

    public static string Format(DateTimeOffset value, TimeZoneInfo timezone) =>
        TimeZoneInfo.ConvertTime(value, timezone).ToString("dd/MM/yyyy HH:mm");
}

