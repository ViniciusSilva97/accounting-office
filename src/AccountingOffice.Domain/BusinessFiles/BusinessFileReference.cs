using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.BusinessFiles;

public sealed class BusinessFileReference : Entity
{
    private BusinessFileReference()
    {
    }

    internal BusinessFileReference(
        Guid businessFileId,
        BusinessFileReferenceData data,
        DateTimeOffset createdAt)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (businessFileId == Guid.Empty)
        {
            throw new DomainValidationException("A referência deve pertencer a um arquivo.");
        }

        if (!Enum.IsDefined(data.Role))
        {
            throw new DomainValidationException("O papel da referência fiscal é inválido.");
        }

        BusinessFileId = businessFileId;
        Scheme = Required(data.Scheme, 40, "Informe o esquema da referência fiscal.");
        ValueHash = NormalizeHash(data.ValueHash);
        Role = data.Role;
        CreatedAt = createdAt;
    }

    public Guid BusinessFileId { get; private set; }
    public string Scheme { get; private set; } = string.Empty;
    public string ValueHash { get; private set; } = string.Empty;
    public BusinessFileReferenceRole Role { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private static string NormalizeHash(string value)
    {
        var normalized = value?.Trim().ToLowerInvariant() ?? string.Empty;
        if (normalized.Length != 64 || !normalized.All(Uri.IsHexDigit))
        {
            throw new DomainValidationException(
                "A referência fiscal deve possuir um hash SHA-256 válido.");
        }

        return normalized;
    }

    private static string Required(string value, int maximumLength, string message)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainValidationException(message);
        }

        var normalized = value.Trim().ToUpperInvariant();
        if (normalized.Length > maximumLength)
        {
            throw new DomainValidationException(
                $"O conteúdo deve ter no máximo {maximumLength} caracteres.");
        }

        return normalized;
    }
}
