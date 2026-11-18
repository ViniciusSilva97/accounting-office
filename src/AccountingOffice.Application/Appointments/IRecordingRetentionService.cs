namespace AccountingOffice.Application.Appointments;

public interface IRecordingRetentionService
{
    Task RequestRemovalAsync(Guid userId, Guid recordingId, bool confirmed, CancellationToken ct);
}
