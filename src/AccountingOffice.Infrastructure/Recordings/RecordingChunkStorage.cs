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
    public async Task VerifyAsync(Guid capture, int sequence, string hash, long size, CancellationToken ct)
    {
        var path = PathFor(capture, sequence, hash);
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous);
        if (file.Length != size || Convert.ToHexString(await SHA256.HashDataAsync(file, ct)).ToLowerInvariant() != hash)
            throw new DomainValidationException("Um bloco armazenado está incompleto ou divergente.");
        if (sequence == 0)
        {
            file.Position = 0; var header = new byte[4]; await file.ReadExactlyAsync(header, ct);
            if (!header.AsSpan().SequenceEqual(new byte[] { 0x1a, 0x45, 0xdf, 0xa3 })) throw new DomainValidationException("Cabeçalho WebM inválido.");
        }
    }
}
