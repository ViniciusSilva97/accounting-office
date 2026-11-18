using System.Security.Cryptography;
using System.Text;
using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure.Recordings;
using Microsoft.Extensions.Options;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class RecordingAssemblyStorageTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "recording-assembly-" + Guid.NewGuid().ToString("N"));
    private readonly Guid capture = Guid.NewGuid();
    private RecordingChunkStorage Storage(long maximum = 268435456) =>
        new(Options.Create(new RecordingCaptureOptions { RootPath = root, MaximumRecordingBytes = maximum }));

    private static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    private static string Manifest(IReadOnlyList<AppointmentRecordingChunk> receipts) =>
        Hash(Encoding.UTF8.GetBytes(string.Concat(receipts.Select(r => FormattableString.Invariant($"{r.Sequence}:{r.Bytes}:{r.Hash}\n")))));

    private async Task<AppointmentRecordingChunk[]> StoreAsync(params byte[][] chunks)
    {
        var storage = Storage();
        var receipts = new List<AppointmentRecordingChunk>();
        for (var i = 0; i < chunks.Length; i++)
        {
            using var input = new MemoryStream(chunks[i]);
            await storage.PutAsync(capture, i, Hash(chunks[i]), input, default);
            receipts.Add(new(capture, i, chunks[i].Length, Hash(chunks[i])));
        }
        return receipts.ToArray();
    }

    [Fact]
    public async Task Concatenation_preserves_all_bytes_order_and_inputs_with_bounded_writes()
    {
        var first = new byte[RecordingCaptureOptions.MaximumChunkBytes];
        first[0] = 0x1a; first[1] = 0x45; first[2] = 0xdf; first[3] = 0xa3;
        first[^1] = 127;
        var last = new byte[] { 10, 20, 30 };
        var receipts = await StoreAsync(first, last);
        using var output = new BoundedWriteStream();
        await Storage().CopyVerifiedAsync(capture, receipts, 2, first.Length + last.Length, Manifest(receipts), output, default);
        Assert.Equal(first.Concat(last).ToArray(), output.ToArray());
        Assert.InRange(output.LargestWrite, 1, 65536);
        Assert.Equal(2, Directory.GetFiles(root, "*.chunk", SearchOption.AllDirectories).Length);
        // Repeating verification is deterministic and creates no assembled/published media.
        await Storage().CopyVerifiedAsync(capture, receipts, 2, first.Length + last.Length, Manifest(receipts), Stream.Null, default);
        Assert.Equal(3, Directory.GetFiles(root, "*", SearchOption.AllDirectories).Length);
        Assert.Single(Directory.GetFiles(Path.Combine(root, ".leases"), "*.lock"));
    }

    [Theory]
    [InlineData("sequence")]
    [InlineData("capture")]
    [InlineData("hash")]
    [InlineData("manifest")]
    [InlineData("count")]
    [InlineData("total")]
    [InlineData("oversize")]
    [InlineData("quota")]
    public async Task Invalid_manifests_are_rejected_before_any_output(string failure)
    {
        var receipts = await StoreAsync(new byte[] { 0x1a, 0x45, 0xdf, 0xa3, 1 });
        var original = receipts[0];
        if (failure == "sequence") receipts[0] = new(capture, 1, original.Bytes, original.Hash);
        if (failure == "capture") receipts[0] = new(Guid.NewGuid(), 0, original.Bytes, original.Hash);
        if (failure == "hash") receipts[0] = new(capture, 0, original.Bytes, "../invalid");
        if (failure == "oversize") receipts[0] = new(capture, 0, RecordingCaptureOptions.MaximumChunkBytes + 1L, original.Hash);
        using var output = new MemoryStream();
        await Assert.ThrowsAnyAsync<DomainException>(() => Storage(failure == "quota" ? 4 : 268435456).CopyVerifiedAsync(
            capture, receipts, failure == "count" ? 2 : 1, failure == "total" ? 6 : 5,
            failure == "manifest" ? new string('a', 64) : Manifest(receipts), output, default));
        Assert.Empty(output.ToArray());
    }

    [Theory]
    [InlineData("content")]
    [InlineData("size")]
    [InlineData("missing")]
    [InlineData("header")]
    [InlineData("short")]
    public async Task Corrupt_or_missing_chunks_fail_even_with_a_consistent_receipt_manifest(string failure)
    {
        var bytes = failure == "short" ? new byte[] { 0x1a, 0x45 } :
            new byte[] { 0x1a, 0x45, 0xdf, 0xa3, 1 };
        if (failure == "header") bytes[0] = 0;
        var receipts = await StoreAsync(bytes);
        var path = Storage().PathFor(capture, 0, receipts[0].Hash);
        if (failure == "content") { bytes[^1] = 99; await File.WriteAllBytesAsync(path, bytes); }
        if (failure == "size") await File.WriteAllBytesAsync(path, new byte[] { 1 });
        if (failure == "missing") File.Delete(path);
        using var output = new MemoryStream();
        var error = await Record.ExceptionAsync(() => Storage().CopyVerifiedAsync(
            capture, receipts, 1, receipts[0].Bytes, Manifest(receipts), output, default));
        if (failure == "missing") Assert.IsType<FileNotFoundException>(error);
        else Assert.IsType<DomainValidationException>(error);
        Assert.DoesNotContain(Directory.GetFiles(root, "*", SearchOption.AllDirectories), p => p.EndsWith(".webm"));
    }

    [Fact]
    public async Task Output_failure_preserves_chunks_for_a_new_attempt()
    {
        var receipts = await StoreAsync(new byte[] { 0x1a, 0x45, 0xdf, 0xa3, 1 });
        using var output = new FailedOutput();
        await Assert.ThrowsAsync<IOException>(() => Storage().CopyVerifiedAsync(
            capture, receipts, 1, 5, Manifest(receipts), output, default));
        using var retry = new MemoryStream();
        await Storage().CopyVerifiedAsync(capture, receipts, 1, 5, Manifest(receipts), retry, default);
        Assert.Equal(new byte[] { 0x1a, 0x45, 0xdf, 0xa3, 1 }, retry.ToArray());
    }

    [Fact]
    public async Task Cancellation_prevents_writing_and_preserves_inputs()
    {
        var receipts = await StoreAsync(new byte[] { 0x1a, 0x45, 0xdf, 0xa3, 1 });
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        using var output = new MemoryStream();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Storage().CopyVerifiedAsync(
            capture, receipts, 1, 5, Manifest(receipts), output, cancellation.Token));
        Assert.Empty(output.ToArray());
        Assert.Single(Directory.GetFiles(root, "*.chunk", SearchOption.AllDirectories));
    }

    private sealed class BoundedWriteStream : MemoryStream
    {
        public int LargestWrite { get; private set; }
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            LargestWrite = Math.Max(LargestWrite, buffer.Length);
            return base.WriteAsync(buffer, cancellationToken);
        }
    }

    private sealed class FailedOutput : MemoryStream
    {
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromException(new IOException("Simulated storage failure."));
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }
}
