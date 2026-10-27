using System.Security.Cryptography;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.BusinessFiles;
using AccountingOffice.Domain.Common;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Infrastructure.Storage;

public sealed class LocalBusinessFileStorage(
    IOptions<BusinessFileStorageOptions> configuredOptions) : IBusinessFileStorage
{
    private const int BufferSize = 81920;
    private static readonly IReadOnlyDictionary<string, string> SupportedTypes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [".xml"] = "application/xml",
            [".txt"] = "text/plain",
            [".csv"] = "text/csv",
            [".ofx"] = "application/x-ofx",
            [".afd"] = "text/plain",
            [".aej"] = "text/plain",
            [".rem"] = "text/plain",
            [".ret"] = "text/plain",
        };

    public async Task<StoredBusinessFileData> SaveAsync(
        Stream content,
        string originalFileName,
        string declaredContentType,
        CancellationToken cancellationToken)
    {
        var options = configuredOptions.Value;
        if (options.MaxFileSizeBytes <= 0)
        {
            throw new InvalidOperationException(
                "BusinessFileStorage:MaxFileSizeBytes deve ser maior que zero.");
        }

        var safeName = Path.GetFileName(originalFileName.Replace('\\', '/')).Trim();
        if (string.IsNullOrWhiteSpace(safeName) || safeName.Length > 255)
        {
            throw new DomainValidationException("O nome do arquivo empresarial é inválido.");
        }

        var extension = Path.GetExtension(safeName).ToLowerInvariant();
        if (!SupportedTypes.TryGetValue(extension, out var expectedContentType))
        {
            throw new DomainValidationException(
                "Envie XML, TXT, CSV, OFX, AFD, AEJ, REM ou RET.");
        }

        ValidateDeclaredContentType(declaredContentType, expectedContentType);
        var root = Path.GetFullPath(options.RootPath);
        Directory.CreateDirectory(root);
        var datePath = DateTimeOffset.UtcNow.ToString("yyyy/MM");
        var directory = Path.Combine(root, datePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(directory);
        var temporaryPath = Path.Combine(directory, $".{Guid.NewGuid():N}.upload");

        try
        {
            long size = 0;
            var prefix = new byte[4096];
            var prefixLength = 0;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var destination = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                BufferSize,
                FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                var buffer = new byte[BufferSize];
                int read;
                while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    size += read;
                    if (size > options.MaxFileSizeBytes)
                    {
                        throw new DomainValidationException(
                            $"O arquivo deve ter no máximo {options.MaxFileSizeBytes / 1024 / 1024} MB.");
                    }

                    if (prefixLength < prefix.Length)
                    {
                        var copyLength = Math.Min(prefix.Length - prefixLength, read);
                        buffer.AsSpan(0, copyLength).CopyTo(prefix.AsSpan(prefixLength));
                        prefixLength += copyLength;
                    }

                    hash.AppendData(buffer, 0, read);
                    await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }
            }

            if (size == 0)
            {
                throw new DomainValidationException("O arquivo está vazio.");
            }

            if (prefix.AsSpan(0, prefixLength).Contains((byte)0))
            {
                throw new DomainValidationException(
                    "O conteúdo binário não corresponde ao formato textual informado.");
            }

            var storedFileName = $"{Guid.NewGuid():N}{extension}";
            var finalPath = Path.Combine(directory, storedFileName);
            File.Move(temporaryPath, finalPath);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(
                    finalPath,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }

            return new StoredBusinessFileData(
                $"{datePath}/{storedFileName}",
                safeName,
                expectedContentType,
                size,
                Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant());
        }
        catch
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }

            throw;
        }
    }

    public Task<Stream> OpenReadAsync(
        string storageKey,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = ResolvePath(storageKey);
        if (!File.Exists(path))
        {
            throw new DomainNotFoundException("O arquivo empresarial armazenado não foi encontrado.");
        }

        Stream stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            BufferSize,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Task.FromResult(stream);
    }

    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = ResolvePath(storageKey);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    private string ResolvePath(string storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey) || Path.IsPathRooted(storageKey))
        {
            throw new InvalidOperationException("Chave de armazenamento inválida.");
        }

        var root = Path.GetFullPath(configuredOptions.Value.RootPath);
        var path = Path.GetFullPath(
            Path.Combine(root, storageKey.Replace('/', Path.DirectorySeparatorChar)));
        if (!path.StartsWith(
                root + Path.DirectorySeparatorChar,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Chave de armazenamento inválida.");
        }

        return path;
    }

    private static void ValidateDeclaredContentType(
        string declaredContentType,
        string expectedContentType)
    {
        if (string.IsNullOrWhiteSpace(declaredContentType))
        {
            return;
        }

        var declared = declaredContentType.Split(';', 2)[0].Trim();
        if (string.Equals(declared, "application/octet-stream", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var compatibleXml = expectedContentType == "application/xml"
            && string.Equals(declared, "text/xml", StringComparison.OrdinalIgnoreCase);
        var compatibleText = expectedContentType == "text/plain"
            && string.Equals(declared, "application/octet-stream", StringComparison.OrdinalIgnoreCase);
        if (!compatibleXml
            && !compatibleText
            && !string.Equals(declared, expectedContentType, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainValidationException(
                "O tipo declarado não corresponde à extensão do arquivo.");
        }
    }
}

