using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Documents;

public sealed class ClientDocumentVersion : Entity
{
    private ClientDocumentVersion()
    {
    }

    internal ClientDocumentVersion(
        Guid documentId,
        int number,
        StoredClientDocumentData file,
        ClientDocumentActorKind uploadedByKind,
        Guid uploadedById,
        DateTimeOffset uploadedAt)
    {
        DocumentId = documentId;
        Number = number;
        StorageKey = file.StorageKey;
        OriginalFileName = file.OriginalFileName;
        ContentType = file.ContentType;
        SizeBytes = file.SizeBytes;
        Sha256 = file.Sha256;
        UploadedByKind = uploadedByKind;
        UploadedById = uploadedById;
        UploadedAt = uploadedAt;
    }

    public Guid DocumentId { get; private set; }
    public int Number { get; private set; }
    public string StorageKey { get; private set; } = string.Empty;
    public string OriginalFileName { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public long SizeBytes { get; private set; }
    public string Sha256 { get; private set; } = string.Empty;
    public ClientDocumentActorKind UploadedByKind { get; private set; }
    public Guid UploadedById { get; private set; }
    public DateTimeOffset UploadedAt { get; private set; }
}

