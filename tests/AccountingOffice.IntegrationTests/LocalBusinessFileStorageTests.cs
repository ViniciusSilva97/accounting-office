using System.Security.Cryptography;
using System.Text;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure.Storage;
using Microsoft.Extensions.Options;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class LocalBusinessFileStorageTests
{
    [Fact]
    public async Task Xml_is_saved_hashed_opened_and_deleted()
    {
        var root = Path.Combine(Path.GetTempPath(), $"business-files-{Guid.NewGuid():N}");
        try
        {
            var storage = Create(root);
            var bytes = Encoding.UTF8.GetBytes("<root />");
            await using var upload = new MemoryStream(bytes);
            var stored = await storage.SaveAsync(
                upload,
                "../sample.xml",
                "text/xml",
                CancellationToken.None);

            Assert.Equal("sample.xml", stored.OriginalFileName);
            Assert.Equal("application/xml", stored.ContentType);
            Assert.Equal(bytes.Length, stored.SizeBytes);
            Assert.Equal(
                Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),
                stored.Sha256);

            await using var opened = await storage.OpenReadAsync(
                stored.StorageKey,
                CancellationToken.None);
            using var reader = new StreamReader(opened, Encoding.UTF8);
            Assert.Equal("<root />", await reader.ReadToEndAsync());

            await storage.DeleteAsync(stored.StorageKey, CancellationToken.None);
            await Assert.ThrowsAsync<DomainNotFoundException>(
                () => storage.OpenReadAsync(stored.StorageKey, CancellationToken.None));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Invalid_extension_mime_binary_and_size_are_rejected()
    {
        var root = Path.Combine(Path.GetTempPath(), $"business-files-{Guid.NewGuid():N}");
        try
        {
            var storage = Create(root, maximumSize: 4);
            await Assert.ThrowsAsync<DomainValidationException>(
                () => storage.SaveAsync(
                    new MemoryStream("text"u8.ToArray()),
                    "file.exe",
                    "application/octet-stream",
                    CancellationToken.None));
            await Assert.ThrowsAsync<DomainValidationException>(
                () => storage.SaveAsync(
                    new MemoryStream("<a/>"u8.ToArray()),
                    "file.xml",
                    "image/png",
                    CancellationToken.None));
            await Assert.ThrowsAsync<DomainValidationException>(
                () => storage.SaveAsync(
                    new MemoryStream([0x00, 0x01]),
                    "file.txt",
                    "text/plain",
                    CancellationToken.None));
            await Assert.ThrowsAsync<DomainValidationException>(
                () => storage.SaveAsync(
                    new MemoryStream("large"u8.ToArray()),
                    "file.txt",
                    "text/plain",
                    CancellationToken.None));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Invalid_configuration_and_storage_key_are_rejected()
    {
        var root = Path.Combine(Path.GetTempPath(), $"business-files-{Guid.NewGuid():N}");
        var invalid = Create(root, maximumSize: 0);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => invalid.SaveAsync(
                new MemoryStream("text"u8.ToArray()),
                "file.txt",
                "text/plain",
                CancellationToken.None));

        var storage = Create(root);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => storage.OpenReadAsync("../escape.txt", CancellationToken.None));
    }

    private static LocalBusinessFileStorage Create(
        string root,
        long maximumSize = 1024) =>
        new(
            Options.Create(
                new BusinessFileStorageOptions
                {
                    RootPath = root,
                    MaxFileSizeBytes = maximumSize,
                }));
}

