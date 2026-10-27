using System.Security.Cryptography;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Infrastructure.Storage;

public sealed class LocalClientDocumentStorage(
    IOptions<ClientDocumentStorageOptions> configuredOptions) : IClientDocumentStorage
{
    private const int BufferSize = 81920;

    public async Task<StoredClientDocumentData> SaveAsync(
        Stream content,
        string originalFileName,
        string declaredContentType,
        CancellationToken cancellationToken)
    {
        var options = configuredOptions.Value;
        if (options.MaxFileSizeBytes <= 0)
        {
            throw new InvalidOperationException(
                "DocumentStorage:MaxFileSizeBytes deve ser maior que zero.");
        }

        var safeName = Path.GetFileName(originalFileName.Replace('\\', '/')).Trim();
        if (string.IsNullOrWhiteSpace(safeName) || safeName.Length > 255)
        {
            throw new DomainValidationException("O nome do arquivo é inválido.");
        }

        var extension = Path.GetExtension(safeName).ToLowerInvariant();
        if (extension is not ".pdf" and not ".png" and not ".jpg" and not ".jpeg")
        {
            throw new DomainValidationException(
                "Este campo aceita somente PDF, PNG ou JPEG. Para XML, TXT, CSV, OFX, AFD, AEJ, REM ou RET, use 'Arquivos e validações'.");
        }

        var root = Path.GetFullPath(options.RootPath);
        Directory.CreateDirectory(root);
        var datePath = DateTimeOffset.UtcNow.ToString("yyyy/MM");
        var directory = Path.Combine(root, datePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(directory);
        var temporaryPath = Path.Combine(directory, $".{Guid.NewGuid():N}.upload");

        try
        {
            long size = 0;
            var signature = new byte[8];
            var signatureLength = 0;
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

                    if (signatureLength < signature.Length)
                    {
                        var copyLength = Math.Min(signature.Length - signatureLength, read);
                        buffer.AsSpan(0, copyLength)
                            .CopyTo(signature.AsSpan(signatureLength));
                        signatureLength += copyLength;
                    }

                    hash.AppendData(buffer, 0, read);
                    await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }
            }

            if (size == 0)
            {
                throw new DomainValidationException("O arquivo está vazio.");
            }

            var detected = Detect(signature.AsSpan(0, signatureLength));
            if (detected is null || !ExtensionMatches(extension, detected.Value.Extension))
            {
                throw new DomainValidationException(
                    "O conteúdo do arquivo não corresponde a um PDF, PNG ou JPEG válido.");
            }

            if (!string.IsNullOrWhiteSpace(declaredContentType)
                && !string.Equals(
                    declaredContentType.Split(';', 2)[0].Trim(),
                    detected.Value.ContentType,
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new DomainValidationException(
                    "O tipo declarado do arquivo não corresponde ao conteúdo enviado.");
            }

            var storedFileName = $"{Guid.NewGuid():N}{detected.Value.Extension}";
            var finalPath = Path.Combine(directory, storedFileName);
            File.Move(temporaryPath, finalPath);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(
                    finalPath,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }

            return new StoredClientDocumentData(
                $"{datePath}/{storedFileName}",
                safeName,
                detected.Value.ContentType,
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
            throw new DomainNotFoundException("O arquivo armazenado não foi encontrado.");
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

    private static (string Extension, string ContentType)? Detect(ReadOnlySpan<byte> signature)
    {
        if (signature.Length >= 5
            && signature[..5].SequenceEqual("%PDF-"u8))
        {
            return (".pdf", "application/pdf");
        }

        ReadOnlySpan<byte> png = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];
        if (signature.Length >= png.Length && signature[..png.Length].SequenceEqual(png))
        {
            return (".png", "image/png");
        }

        if (signature.Length >= 3
            && signature[0] == 0xff
            && signature[1] == 0xd8
            && signature[2] == 0xff)
        {
            return (".jpg", "image/jpeg");
        }

        return null;
    }

    private static bool ExtensionMatches(string supplied, string detected) =>
        supplied == detected
        || (detected == ".jpg" && supplied == ".jpeg");
}

