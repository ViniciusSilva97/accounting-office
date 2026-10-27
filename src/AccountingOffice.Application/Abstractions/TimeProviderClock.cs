namespace AccountingOffice.Application.Abstractions;

public interface IApplicationClock
{
    DateTimeOffset UtcNow { get; }
    DateOnly Today(string timezone);
}

public sealed class SystemApplicationClock : IApplicationClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;

    public DateOnly Today(string timezone)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(timezone);
        var local = TimeZoneInfo.ConvertTime(UtcNow, zone);
        return DateOnly.FromDateTime(local.DateTime);
    }
}

