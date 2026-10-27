using AccountingOffice.Domain.Documents;

namespace AccountingOffice.Application.Documents;

internal static class ClientDocumentSnapshotFactory
{
    public static ClientDocumentSnapshot Create(
        ClientDocument document,
        bool portalView = false)
    {
        var versions = document.Versions
            .Where(version => !portalView || document.CanClientDownload(version))
            .OrderByDescending(version => version.Number)
            .Select(version => new ClientDocumentVersionSnapshot(
                version.Id,
                version.Number,
                version.OriginalFileName,
                version.ContentType,
                version.SizeBytes,
                version.Sha256,
                version.UploadedByKind,
                version.UploadedAt))
            .ToArray();
        return new ClientDocumentSnapshot(
            document.Id,
            document.ClientId,
            document.Title,
            document.Category,
            document.Competence,
            document.Status,
            document.DeliveredVersionId,
            document.CreatedAt,
            document.UpdatedAt,
            document.DeliveredAt,
            versions,
            document.Activities
                .OrderByDescending(activity => activity.OccurredAt)
                .Select(activity => new ClientDocumentActivitySnapshot(
                    activity.Id,
                    activity.ActorKind,
                    activity.Type,
                    activity.PreviousStatus,
                    activity.CurrentStatus,
                    activity.OccurredAt))
                .ToArray());
    }
}

