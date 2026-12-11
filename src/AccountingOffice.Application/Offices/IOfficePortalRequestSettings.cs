namespace AccountingOffice.Application.Offices;

public interface IOfficePortalRequestSettings
{
    Task<OfficePortalSettingsSnapshot> ReadAsync(Guid actorId, CancellationToken cancellationToken);
    Task SetOpeningAsync(Guid actorId, bool enabled, CancellationToken cancellationToken);
    Task SetRequestsAsync(Guid actorId, bool enabled, CancellationToken cancellationToken);
    Task SetFileUploadAsync(Guid actorId, bool enabled, CancellationToken cancellationToken);
    Task SetDocumentsAsync(Guid actorId, bool enabled, CancellationToken cancellationToken);
    Task SetConversationsAsync(Guid actorId, bool enabled, CancellationToken cancellationToken);
    Task SetMeetingsAsync(Guid actorId, bool enabled, CancellationToken cancellationToken);
}

public sealed record OfficePortalSettingsSnapshot(
    bool RequestOpeningEnabled, bool FileUploadEnabled, bool DocumentsEnabled, bool ConversationsEnabled,
    bool MeetingsEnabled, bool RequestsEnabled);
