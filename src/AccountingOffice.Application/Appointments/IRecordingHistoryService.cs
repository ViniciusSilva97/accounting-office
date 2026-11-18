namespace AccountingOffice.Application.Appointments;

public sealed record RecordingHistoryRow(Guid Id, Guid AppointmentId, string ClientName, string Subject,
    DateTimeOffset StartedAt, string State, long DurationMilliseconds, bool CanWatch, bool CanDownload, bool CanManage)
{
    public bool CanRemove { get; init; }
}
public sealed record RecordingHistoryPage(IReadOnlyList<RecordingHistoryRow> Rows, int Page, bool HasNextPage)
{
    public TimeZoneInfo TimeZone { get; init; } = TimeZoneInfo.Utc;
}
public sealed record RecordingContactAccess(Guid ContactId, string Name, bool Available, bool CanWatch, bool CanDownload);
public sealed record RecordingAccessOverview(RecordingHistoryRow Recording, IReadOnlyList<RecordingContactAccess> Contacts);

public interface IRecordingHistoryService
{
    Task<RecordingHistoryPage> ReadAsync(Guid userId, Guid? appointmentId, int page, CancellationToken ct);
    Task<RecordingHistoryRow> ReadOneAsync(Guid userId, Guid recordingId, CancellationToken ct);
    Task<RecordingAccessOverview> ReadAccessAsync(Guid userId, Guid recordingId, CancellationToken ct);
    Task ChangeAccessAsync(Guid userId, Guid recordingId, Guid contactId, bool canWatch, bool canDownload, CancellationToken ct);
    // Ownership of the verified, seekable stream passes to the caller. No physical path leaves Infrastructure.
    Task<Stream> OpenAsync(Guid userId, Guid recordingId, bool download, CancellationToken ct);
}

public interface IRecordingMediaStorage
{
    Task<Stream> OpenVerifiedAsync(Guid recordingId, int attempt, long bytes, string hash, CancellationToken ct);
}
