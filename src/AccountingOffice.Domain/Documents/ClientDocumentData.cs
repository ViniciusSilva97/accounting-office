namespace AccountingOffice.Domain.Documents;

public sealed record StoredClientDocumentData(
    string StorageKey,
    string OriginalFileName,
    string ContentType,
    long SizeBytes,
    string Sha256);

