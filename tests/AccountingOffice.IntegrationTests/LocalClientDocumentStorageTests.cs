using System.Text;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure.Storage;
using Microsoft.Extensions.Options;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class LocalClientDocumentStorageTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "accounting-office-document-tests",
        Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task Valid_pdf_is_stored_with_opaque_name_and_can_be_read_and_deleted()
    {
        var storage = CreateStorage(1024);
        var bytes = Encoding.UTF8.GetBytes("%PDF-1.7 fictitious document");

        var stored = await storage.SaveAsync(
            new MemoryStream(bytes),
            "../guia outubro.pdf",
            "application/pdf",
            CancellationToken.None);

        Assert.Equal("guia outubro.pdf", stored.OriginalFileName);
        Assert.Equal("application/pdf", stored.ContentType);
        Assert.Equal(bytes.Length, stored.SizeBytes);
        Assert.EndsWith(".pdf", stored.StorageKey, StringComparison.Ordinal);
        Assert.DoesNotContain("guia outubro", stored.StorageKey, StringComparison.Ordinal);
        await using var stream = await storage.OpenReadAsync(
            stored.StorageKey,
            CancellationToken.None);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        Assert.Equal("%PDF-1.7 fictitious document", await reader.ReadToEndAsync());
        await storage.DeleteAsync(stored.StorageKey, CancellationToken.None);
        await Assert.ThrowsAsync<DomainNotFoundException>(
            () => storage.OpenReadAsync(stored.StorageKey, CancellationToken.None));
    }

    [Fact]
    public async Task Invalid_signature_mismatched_type_and_oversize_are_rejected()
    {
        var storage = CreateStorage(24);
        await Assert.ThrowsAsync<DomainValidationException>(
            () => storage.SaveAsync(
                new MemoryStream("not a pdf"u8.ToArray()),
                "file.pdf",
                "application/pdf",
                CancellationToken.None));
        await Assert.ThrowsAsync<DomainValidationException>(
            () => storage.SaveAsync(
                new MemoryStream("%PDF-1.7 valid"u8.ToArray()),
                "file.pdf",
                "image/png",
                CancellationToken.None));
        await Assert.ThrowsAsync<DomainValidationException>(
            () => storage.SaveAsync(
                new MemoryStream(Encoding.UTF8.GetBytes("%PDF-1.7 content larger than limit")),
                "file.pdf",
                "application/pdf",
                CancellationToken.None));
    }

    [Fact]
    public async Task Unsupported_extension_and_path_traversal_are_rejected()
    {
        var storage = CreateStorage(1024);
        await Assert.ThrowsAsync<DomainValidationException>(
            () => storage.SaveAsync(
                new MemoryStream("%PDF-1.7 valid"u8.ToArray()),
                "malware.exe",
                "application/pdf",
                CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => storage.OpenReadAsync("../../outside.pdf", CancellationToken.None));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private LocalClientDocumentStorage CreateStorage(long maximumSize) =>
        new(
            Options.Create(
                new ClientDocumentStorageOptions
                {
                    RootPath = _root,
                    MaxFileSizeBytes = maximumSize,
                }));
}

