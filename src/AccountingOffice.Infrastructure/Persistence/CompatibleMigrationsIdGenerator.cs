using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence;

public sealed class CompatibleMigrationsIdGenerator : IMigrationsIdGenerator
{
    private static readonly Regex IdPattern = new(
        @"^(?:[0-9]{12}|[0-9]{14})_.+", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private readonly object _timestampLock = new();
    private DateTime _lastTimestamp;

    public string GenerateId(string name)
    {
        lock (_timestampLock)
        {
            var now = DateTime.UtcNow;
            var timestamp = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond));
            if (timestamp <= _lastTimestamp)
                timestamp = _lastTimestamp.AddSeconds(1);
            _lastTimestamp = timestamp;
            return timestamp.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + "_" + name;
        }
    }

    public string GetName(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return id[(id.IndexOf('_') + 1)..];
    }

    public bool IsValidId(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return IdPattern.IsMatch(value);
    }
}
