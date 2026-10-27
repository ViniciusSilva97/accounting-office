using AccountingOffice.Domain.Documents;

namespace AccountingOffice.Application.Documents;

public sealed record ClientDocumentUpload(
    Stream Content,
    string FileName,
    string ContentType);

public sealed record UploadPortalDocumentCommand(
    Guid ClientId,
    Guid ContactId,
    string Title,
    ClientDocumentCategory Category,
    DateOnly? Competence,
    ClientDocumentUpload Upload);

public sealed record UploadOfficeDocumentVersionCommand(
    Guid ActorId,
    Guid ClientId,
    Guid DocumentId,
    ClientDocumentUpload Upload);

public sealed record ClassifyClientDocumentCommand(
    Guid ActorId,
    Guid ClientId,
    Guid DocumentId,
    string Title,
    ClientDocumentCategory Category,
    DateOnly? Competence);

public sealed record DeliverClientDocumentCommand(
    Guid ActorId,
    Guid ClientId,
    Guid DocumentId);

public sealed record CompleteClientDocumentReviewCommand(
    Guid ActorId,
    Guid ClientId,
    Guid DocumentId);

public sealed record ClientDocumentVersionSnapshot(
    Guid Id,
    int Number,
    string OriginalFileName,
    string ContentType,
    long SizeBytes,
    string Sha256,
    ClientDocumentActorKind UploadedByKind,
    DateTimeOffset UploadedAt);

public sealed record ClientDocumentActivitySnapshot(
    Guid Id,
    ClientDocumentActorKind ActorKind,
    ClientDocumentActivityType Type,
    ClientDocumentStatus PreviousStatus,
    ClientDocumentStatus CurrentStatus,
    DateTimeOffset OccurredAt);

public sealed record ClientDocumentSnapshot(
    Guid Id,
    Guid ClientId,
    string Title,
    ClientDocumentCategory Category,
    DateOnly? Competence,
    ClientDocumentStatus Status,
    Guid? DeliveredVersionId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? DeliveredAt,
    IReadOnlyList<ClientDocumentVersionSnapshot> Versions,
    IReadOnlyList<ClientDocumentActivitySnapshot> Activities);

public sealed record ClientDocumentDownload(
    Stream Content,
    string FileName,
    string ContentType);

