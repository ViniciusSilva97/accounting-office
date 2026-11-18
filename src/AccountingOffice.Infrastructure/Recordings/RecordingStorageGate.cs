using AccountingOffice.Domain.Common;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Infrastructure.Recordings;

// Stable files outside the media directory. Never unlink/recreate a lock inode.
// Read-only FileStream leases use shared OS locks; cleanup needs an exclusive lease.
internal sealed class RecordingStorageGate(IOptions<RecordingCaptureOptions> options)
{
    private string PathFor(Guid id, string extension)
    {
        if (id == Guid.Empty) throw new DomainValidationException("Gravação inválida.");
        var directory = Path.Combine(Path.GetFullPath(options.Value.RootPath), ".leases");
        Directory.CreateDirectory(directory); RejectLink(directory);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var path = Path.Combine(directory, id.ToString("N") + extension);
        if (File.Exists(path)) RejectLink(path);
        return path;
    }

    private string LockPath(Guid id)
    {
        var path = PathFor(id, ".lock");
        if (!File.Exists(path))
        {
            try { using var created = new FileStream(path, PrivateOptions(FileMode.CreateNew, FileAccess.ReadWrite, FileShare.ReadWrite)); }
            catch (IOException) when (File.Exists(path)) { RejectLink(path); }
        }
        return path;
    }

    public FileStream Shared(Guid id)
    {
        var lease = new FileStream(LockPath(id), FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (File.Exists(PathFor(id, ".removed"))) throw new DomainConflictException("A remoção dos arquivos desta gravação já foi iniciada.");
            return lease;
        }
        catch { lease.Dispose(); throw; }
    }

    public FileStream? TryExclusive(Guid id)
    {
        var path = LockPath(id);
        FileStream lease;
        try { lease = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { return null; }
        try
        {
            // FileShare is best effort on Unix and can be disabled. Fail closed on unsupported mounts/settings.
            var blocked = false;
            try { using var probe = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read); }
            catch (IOException) { blocked = true; }
            if (!blocked) throw new IOException("O armazenamento não oferece a exclusão mútua exigida para remover gravações.");
            return lease;
        }
        catch { lease.Dispose(); throw; }
    }

    public void MarkRemoved(Guid id)
    {
        var path = PathFor(id, ".removed");
        if (File.Exists(path)) return;
        using var marker = new FileStream(path, PrivateOptions(FileMode.CreateNew, FileAccess.Write, FileShare.None));
        marker.Write("recording-removal-v1\n"u8); marker.Flush(flushToDisk: true);
    }

    internal static void RejectLink(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("O armazenamento de gravações não permite links simbólicos.");
    }
    private static FileStreamOptions PrivateOptions(FileMode mode, FileAccess access, FileShare share)
    {
        var result = new FileStreamOptions { Mode = mode, Access = access, Share = share };
        if (!OperatingSystem.IsWindows()) result.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        return result;
    }
}

internal sealed class LeasedRecordingStream(Stream media, Stream lease) : Stream
{
    public override bool CanRead => media.CanRead;
    public override bool CanSeek => media.CanSeek;
    public override bool CanWrite => false;
    public override long Length => media.Length;
    public override long Position { get => media.Position; set => media.Position = value; }
    public override int Read(byte[] buffer, int offset, int count) => media.Read(buffer, offset, count);
    public override int Read(Span<byte> buffer) => media.Read(buffer);
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => media.ReadAsync(buffer, cancellationToken);
    public override long Seek(long offset, SeekOrigin origin) => media.Seek(offset, origin);
    public override void Flush() => media.Flush();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    protected override void Dispose(bool disposing)
    {
        if (disposing) { try { media.Dispose(); } finally { lease.Dispose(); } }
        base.Dispose(disposing);
    }
    public override async ValueTask DisposeAsync()
    {
        try { await media.DisposeAsync(); } finally { await lease.DisposeAsync(); }
        GC.SuppressFinalize(this);
    }
}
