using System.Security.Cryptography;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Infrastructure.Recordings;

public sealed class LocalRecordingMediaStorage(RecordingFinalizationStorage storage) : IRecordingMediaStorage
{
    public async Task<Stream> OpenVerifiedAsync(Guid recordingId, int attempt, long bytes, string hash, CancellationToken ct)
    {
        FileStream? stream = null;
        FileStream? lease = null;
        try
        {
            lease = storage.ReadLease(recordingId);
            stream = new FileStream(storage.PathFor(recordingId, attempt, true), FileMode.Open,
                FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.RandomAccess);
            if (stream.Length != bytes || Convert.ToHexString(await SHA256.HashDataAsync(stream, ct)).ToLowerInvariant() != hash)
                throw new DomainConflictException("A gravação armazenada diverge da cópia validada. Solicite uma verificação ao escritório.");
            stream.Position = 0;
            return new LeasedRecordingStream(stream, lease);
        }
        catch (Exception exception)
        {
            if (stream is not null) await stream.DisposeAsync();
            if (lease is not null) await lease.DisposeAsync();
            if (exception is IOException or UnauthorizedAccessException)
                throw new DomainConflictException("A gravação está indisponível no armazenamento. Solicite uma verificação ao escritório.");
            throw;
        }
    }
}
