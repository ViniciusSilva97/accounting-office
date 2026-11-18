using System.Security.Cryptography;
using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Common;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Infrastructure.Recordings;

public sealed class RecordingFinalizationStorage(RecordingChunkStorage chunks, IOptions<RecordingCaptureOptions> options)
{
    internal FileStream ReadLease(Guid capture) => new RecordingStorageGate(options).Shared(capture);
    public string PathFor(Guid capture, int attempt, bool completed)
    {
        if (capture == Guid.Empty || attempt is < 1 or > RecordingFinalization.MaximumAttempts)
            throw new DomainValidationException("Identificador de processamento inválido.");
        return Path.Combine(Path.GetFullPath(options.Value.RootPath), capture.ToString("N"), "finalization",
            $"attempt-{attempt:D2}." + (completed ? "webm" : "partial"));
    }

    // Called only under the per-capture processing lock, before claiming another attempt.
    public void CleanupOrphans(Guid capture)
    {
        for (var attempt = 1; attempt <= RecordingFinalization.MaximumAttempts; attempt++)
        {
            DeleteTemporary(capture, attempt);
            var path = PathFor(capture, attempt, true);
            if (File.Exists(path)) File.Delete(path);
        }
    }

    public void DeleteTemporary(Guid capture, int attempt)
    {
        var path = PathFor(capture, attempt, false);
        if (File.Exists(path)) File.Delete(path);
    }

    public async Task<string> AssembleAsync(RecordingFinalization job, int attempt,
        IReadOnlyList<AppointmentRecordingChunk> receipts, CancellationToken ct)
    {
        var path = PathFor(job.Id, attempt, false);
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var fileOptions = new FileStreamOptions
        { Mode = FileMode.CreateNew, Access = FileAccess.ReadWrite, Share = FileShare.None, BufferSize = 65536, Options = FileOptions.Asynchronous };
        if (!OperatingSystem.IsWindows()) fileOptions.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        await using var file = new FileStream(path, fileOptions);
        using var digest = new DigestOutput(file);
        await chunks.CopyVerifiedAsync(job.Id, receipts, job.SourceChunks, job.SourceBytes, job.ManifestHash, digest, ct);
        await file.FlushAsync(ct);
        file.Flush(flushToDisk: true);
        file.Position = 0;
        var expectedHash = digest.Finish();
        if (Convert.ToHexString(await SHA256.HashDataAsync(file, ct)).ToLowerInvariant() != expectedHash)
            throw new DomainValidationException("A cópia armazenada diverge dos blocos recebidos.");
        return expectedHash;
    }

    public async Task VerifyStagedAsync(RecordingFinalization job, int attempt, string expectedHash, CancellationToken ct)
    {
        await using var file = new FileStream(PathFor(job.Id, attempt, false), FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous);
        if (file.Length != job.SourceBytes || Convert.ToHexString(await SHA256.HashDataAsync(file, ct)).ToLowerInvariant() != expectedHash)
            throw new DomainValidationException("A cópia mudou durante a validação de mídia.");
    }

    public void Promote(Guid capture, int attempt) => File.Move(PathFor(capture, attempt, false), PathFor(capture, attempt, true));

    private sealed class DigestOutput(Stream output) : Stream
    {
        private readonly IncrementalHash digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        public string Finish() => Convert.ToHexString(digest.GetHashAndReset()).ToLowerInvariant();
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => output.Flush();
        public override Task FlushAsync(CancellationToken cancellationToken) => output.FlushAsync(cancellationToken);
        public override void Write(byte[] buffer, int offset, int count)
        { output.Write(buffer, offset, count); digest.AppendData(buffer, offset, count); }
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await output.WriteAsync(buffer, cancellationToken);
            digest.AppendData(buffer.Span);
        }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        { if (disposing) digest.Dispose(); base.Dispose(disposing); }
    }
}
