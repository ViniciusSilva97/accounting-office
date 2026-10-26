namespace AccountingOffice.Domain.BusinessFiles;

public sealed record StoredBusinessFileData(
    string StorageKey,
    string OriginalFileName,
    string ContentType,
    long SizeBytes,
    string Sha256);

public sealed record BusinessFileFindingData(
    string Code,
    BusinessFileFindingSeverity Severity,
    string Message,
    string? Location = null,
    string? Suggestion = null);

public sealed record BusinessFileReferenceData(
    string Scheme,
    string ValueHash,
    BusinessFileReferenceRole Role);

public sealed record StoredBusinessFileArtifactData(
    string StorageKey,
    string FileName,
    string ContentType,
    long SizeBytes,
    string Sha256);

