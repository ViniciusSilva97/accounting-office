using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using AccountingOffice.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace AccountingOffice.Infrastructure.BusinessFiles;

public sealed class PostgreSqlBusinessFileProcessingLeaseProvider(
    string connectionString,
    ILogger<PostgreSqlBusinessFileProcessingLeaseProvider> logger)
    : IBusinessFileProcessingLeaseProvider
{
    public async Task<IBusinessFileProcessingLease?> TryAcquireAsync(
        Guid fileId,
        CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            var key = LockKey(fileId);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT pg_try_advisory_lock(@key);";
            command.Parameters.AddWithValue("key", key);
            var acquired = (bool)(await command.ExecuteScalarAsync(cancellationToken) ?? false);
            if (!acquired)
            {
                await connection.DisposeAsync();
                return null;
            }

            return new Lease(connection, fileId, key, logger);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private static long LockKey(Guid fileId)
    {
        var input = Encoding.UTF8.GetBytes(
            $"accounting-office:business-file:{fileId:D}");
        var hash = SHA256.HashData(input);
        return BinaryPrimitives.ReadInt64BigEndian(hash);
    }

    private sealed class Lease(
        NpgsqlConnection connection,
        Guid fileId,
        long key,
        ILogger logger) : IBusinessFileProcessingLease
    {
        private int _disposed;

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            try
            {
                await using var command = connection.CreateCommand();
                command.CommandText = "SELECT pg_advisory_unlock(@key);";
                command.Parameters.AddWithValue("key", key);
                await command.ExecuteScalarAsync(CancellationToken.None);
            }
            catch (Exception exception)
            {
                NpgsqlConnection.ClearPool(connection);
                logger.LogWarning(
                    exception,
                    "A conexão da trava do arquivo {BusinessFileId} foi descartada durante a liberação.",
                    fileId);
            }
            finally
            {
                await connection.DisposeAsync();
            }
        }
    }
}
