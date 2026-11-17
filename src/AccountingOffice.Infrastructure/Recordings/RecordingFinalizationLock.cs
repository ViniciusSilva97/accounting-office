using Npgsql;

namespace AccountingOffice.Infrastructure.Recordings;

// A dedicated non-pooled connection owns the lock for the whole attempt, without a long DB transaction.
internal sealed class RecordingFinalizationLock(NpgsqlConnection connection) : IAsyncDisposable
{
    public static async Task<RecordingFinalizationLock?> TryAcquireAsync(string connectionString, Guid capture, CancellationToken ct)
    {
        var settings = new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false, ApplicationName = "recording-finalization" };
        var connection = new NpgsqlConnection(settings.ConnectionString);
        try
        {
            await connection.OpenAsync(ct);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT pg_try_advisory_lock(hashtextextended(@key, 0))";
            command.Parameters.AddWithValue("key", $"recording-finalization:{capture:N}");
            if ((bool)(await command.ExecuteScalarAsync(ct) ?? false)) return new(connection);
            await connection.DisposeAsync();
            return null;
        }
        catch { await connection.DisposeAsync(); throw; }
    }

    public async Task CheckAsync(CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1";
        await command.ExecuteScalarAsync(ct);
    }

    public ValueTask DisposeAsync() => connection.DisposeAsync();
}
