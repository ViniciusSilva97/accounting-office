using System.Security.Cryptography;
using AccountingOffice.Domain.Common;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Infrastructure.Recordings;

// Opaque server-generated paths only; independent of documents, never under wwwroot.
public sealed class RecordingChunkStorage(IOptions<RecordingCaptureOptions> options)
{
    public static bool IsHash(string hash) => hash.Length == 64 && hash.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    public string PathFor(Guid capture, int sequence, string hash)
    {
        if (capture == Guid.Empty || sequence is < 0 or >= 2048 || !IsHash(hash)) throw new DomainValidationException("Bloco inválido.");
        return Path.Combine(Path.GetFullPath(options.Value.RootPath), capture.ToString("N"), $"{sequence:D6}.{hash}.chunk");
    }
    public async Task<long> PutAsync(Guid capture, int sequence, string hash, Stream body, CancellationToken ct)
    {
        using var lease = new RecordingStorageGate(options).Shared(capture);
        var destination = PathFor(capture, sequence, hash); var directory = Path.GetDirectoryName(destination)!;
        Directory.CreateDirectory(directory);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var temporary = Path.Combine(directory, $".{Guid.NewGuid():N}.partial");
        try
        {
            long bytes = 0; using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous))
            {
                var buffer = new byte[65536]; int count;
                while ((count = await body.ReadAsync(buffer, ct)) > 0)
                {
                    bytes += count;
                    if (bytes > RecordingCaptureOptions.MaximumChunkBytes) throw new DomainValidationException("O bloco excede 2 MB.");
                    digest.AppendData(buffer, 0, count); await file.WriteAsync(buffer.AsMemory(0, count), ct);
                }
                await file.FlushAsync(ct);
            }
            if (bytes == 0 || Convert.ToHexString(digest.GetHashAndReset()).ToLowerInvariant() != hash)
                throw new DomainValidationException("O hash do bloco não corresponde ao conteúdo.");
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            // A crash between the atomic move and DB commit can leave this exact chunk. A retry repairs its receipt.
            File.Move(temporary, destination, overwrite: true);
            return bytes;
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    public void Delete(Guid capture, int sequence, string hash)
    {
        var path = PathFor(capture, sequence, hash); if (File.Exists(path)) File.Delete(path);
    }
    // Output is a private staging stream owned by the caller. It must be discarded on failure.
    // Successful byte verification does not establish that the WebM container can be decoded.
    public async Task CopyVerifiedAsync(
        Guid capture,
        IReadOnlyList<AccountingOffice.Domain.Appointments.AppointmentRecordingChunk> receipts,
        int expectedChunks,
        long expectedBytes,
        string manifestHash,
        Stream output,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (capture == Guid.Empty || expectedChunks is < 1 or > 2048
            || expectedBytes <= 0
            || expectedBytes > options.Value.MaximumRecordingBytes || !IsHash(manifestHash))
            throw new DomainValidationException("Manifesto ou limite de gravação inválido.");

        using var lease = new RecordingStorageGate(options).Shared(capture);

        if (expectedChunks != receipts.Count) throw new DomainConflictException("Manifesto incompleto ou divergente.");

        long bytes = 0;
        var manifest = new System.Text.StringBuilder();
        for (var index = 0; index < receipts.Count; index++)
        {
            var receipt = receipts[index];
            if (receipt.CaptureId != capture || receipt.Sequence != index
                || receipt.Bytes is <= 0 or > RecordingCaptureOptions.MaximumChunkBytes
                || !IsHash(receipt.Hash) || receipt.Bytes > expectedBytes - bytes)
                throw new DomainConflictException("Manifesto incompleto ou divergente.");
            bytes += receipt.Bytes;
            manifest.Append(FormattableString.Invariant($"{receipt.Sequence}:{receipt.Bytes}:{receipt.Hash}\n"));
        }
        var actualManifest = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(manifest.ToString()))).ToLowerInvariant();
        if (bytes != expectedBytes || actualManifest != manifestHash)
            throw new DomainConflictException("Manifesto incompleto ou divergente.");

        foreach (var receipt in receipts)
            await CopyChunkAsync(capture, receipt.Sequence, receipt.Hash, receipt.Bytes, output, ct);
    }

    public async Task VerifyAsync(Guid capture, int sequence, string hash, long size, CancellationToken ct)
    {
        using var lease = new RecordingStorageGate(options).Shared(capture);
        await CopyChunkAsync(capture, sequence, hash, size, Stream.Null, ct);
    }

    private async Task CopyChunkAsync(Guid capture, int sequence, string hash, long size, Stream output, CancellationToken ct)
    {
        if (size is <= 0 or > RecordingCaptureOptions.MaximumChunkBytes)
            throw new DomainValidationException("Tamanho de bloco inválido.");
        var path = PathFor(capture, sequence, hash);
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous);
        if (file.Length != size)
            throw new DomainValidationException("Um bloco armazenado está incompleto ou divergente.");
        if (sequence == 0)
        {
            if (size < 4) throw new DomainValidationException("Cabeçalho WebM inválido.");
            var header = new byte[4];
            await file.ReadExactlyAsync(header, ct);
            if (!header.AsSpan().SequenceEqual(new byte[] { 0x1a, 0x45, 0xdf, 0xa3 }))
                throw new DomainValidationException("Cabeçalho WebM inválido.");
            file.Position = 0;
        }

        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[65536];
        long copied = 0;
        int count;
        while ((count = await file.ReadAsync(buffer, ct)) > 0)
        {
            copied += count;
            if (copied > size) throw new DomainValidationException("Um bloco armazenado está incompleto ou divergente.");
            digest.AppendData(buffer, 0, count);
            await output.WriteAsync(buffer.AsMemory(0, count), ct);
        }
        if (copied != size || Convert.ToHexString(digest.GetHashAndReset()).ToLowerInvariant() != hash)
            throw new DomainValidationException("Um bloco armazenado está incompleto ou divergente.");
    }
}
