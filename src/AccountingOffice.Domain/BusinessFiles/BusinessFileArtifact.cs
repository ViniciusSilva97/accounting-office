using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.BusinessFiles;

public sealed class BusinessFileArtifact : Entity
{
    private BusinessFileArtifact()
    {
    }

    internal BusinessFileArtifact(
        Guid businessFileId,
        Guid analysisId,
        BusinessFileArtifactType type,
        StoredBusinessFileArtifactData data,
        DateTimeOffset createdAt)
    {
        if (businessFileId == Guid.Empty || analysisId == Guid.Empty)
        {
            throw new DomainValidationException(
                "O artefato deve pertencer a um arquivo e a uma análise.");
        }

        if (!Enum.IsDefined(type))
        {
            throw new DomainValidationException("O tipo do artefato é inválido.");
        }

        ValidateStoredFile(data);
        BusinessFileId = businessFileId;
        AnalysisId = analysisId;
        Type = type;
        StorageKey = data.StorageKey.Trim();
        FileName = data.FileName.Trim();
        ContentType = data.ContentType.Trim();
        SizeBytes = data.SizeBytes;
        Sha256 = data.Sha256.ToLowerInvariant();
        CreatedAt = createdAt;
    }

    public Guid BusinessFileId { get; private set; }
    public Guid AnalysisId { get; private set; }
    public BusinessFileArtifactType Type { get; private set; }
    public string StorageKey { get; private set; } = string.Empty;
    public string FileName { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public long SizeBytes { get; private set; }
    public string Sha256 { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }

    private static void ValidateStoredFile(StoredBusinessFileArtifactData data)
    {
        if (string.IsNullOrWhiteSpace(data.StorageKey)
            || string.IsNullOrWhiteSpace(data.FileName)
            || string.IsNullOrWhiteSpace(data.ContentType)
            || data.SizeBytes <= 0
            || !IsSha256(data.Sha256))
        {
            throw new DomainValidationException("O arquivo derivado é inválido.");
        }

        if (data.StorageKey.Trim().Length > 500
            || data.FileName.Trim().Length > 255
            || data.ContentType.Trim().Length > 100)
        {
            throw new DomainValidationException("Os metadados do arquivo derivado são muito longos.");
        }
    }

    private static bool IsSha256(string value) =>
        value.Length == 64 && value.All(Uri.IsHexDigit);
}

