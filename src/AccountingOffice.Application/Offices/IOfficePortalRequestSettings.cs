using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.Offices;

public interface IOfficePortalRequestSettings
{
    Task<OfficePortalSettingsSnapshot> ReadAsync(Guid actorId, CancellationToken cancellationToken);
    Task<OfficePortalSettingsHistory> ReadRecentHistoryAsync(Guid actorId, CancellationToken cancellationToken);
    Task SetOpeningAsync(Guid actorId, bool enabled, CancellationToken cancellationToken);
    Task SetRequestsAsync(Guid actorId, bool enabled, CancellationToken cancellationToken);
    Task SetFileUploadAsync(Guid actorId, bool enabled, CancellationToken cancellationToken);
    Task SetDocumentsAsync(Guid actorId, bool enabled, CancellationToken cancellationToken);
    Task SetConversationsAsync(Guid actorId, bool enabled, CancellationToken cancellationToken);
    Task SetMeetingsAsync(Guid actorId, bool enabled, CancellationToken cancellationToken);
    Task ApplyProfileAsync(Guid actorId, OfficePortalProfile profile, string expectedSettings,
        CancellationToken cancellationToken);
    Task<OfficePortalSettingsSnapshot> ReadRestorePreviewAsync(Guid actorId, Guid eventId, CancellationToken cancellationToken);
    Task RestoreAsync(Guid actorId, Guid eventId, string expectedSettings, CancellationToken cancellationToken);
}

public enum OfficePortalProfile
{
    Online = 1,
    DocumentConsultation = 2,
    Internal = 3,
}

public static class OfficePortalProfiles
{
    public static OfficePortalSettingsSnapshot SettingsFor(OfficePortalProfile profile) => profile switch
    {
        OfficePortalProfile.Online => new(true, true, true, true, true, true),
        OfficePortalProfile.DocumentConsultation => new(
            RequestOpeningEnabled: false, FileUploadEnabled: false, DocumentsEnabled: true,
            ConversationsEnabled: false, MeetingsEnabled: false, RequestsEnabled: false),
        OfficePortalProfile.Internal => new(false, false, false, false, false, false),
        _ => throw new DomainValidationException("Escolha um perfil de portal válido."),
    };

    public static OfficePortalProfile? Match(OfficePortalSettingsSnapshot settings) =>
        Enum.GetValues<OfficePortalProfile>().Where(profile => SettingsFor(profile) == settings)
            .Select(profile => (OfficePortalProfile?)profile).FirstOrDefault();
}

public sealed record OfficePortalSettingsSnapshot(
    bool RequestOpeningEnabled, bool FileUploadEnabled, bool DocumentsEnabled, bool ConversationsEnabled,
    bool MeetingsEnabled, bool RequestsEnabled)
{
    public string GetRevision() => string.Concat(new[]
    {
        RequestOpeningEnabled, FileUploadEnabled, DocumentsEnabled, ConversationsEnabled, MeetingsEnabled, RequestsEnabled,
    }.Select(enabled => enabled ? "1" : "0"));
}

public sealed record OfficePortalSettingsHistory(
    TimeZoneInfo TimeZone, IReadOnlyList<OfficePortalSettingsHistoryEntry> Entries);

public sealed record OfficePortalSettingsHistoryEntry(
    Guid Id, DateTimeOffset OccurredAt, string ActorName, string Setting,
    bool? Previous, bool? Enabled, OfficePortalProfile? Profile, bool CanRestore);
