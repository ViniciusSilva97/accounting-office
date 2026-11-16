namespace AccountingOffice.Application.Appointments;

public sealed record RecordingPresenceActor(string ConnectionId, Guid UserId, Guid ActorId, bool IsPortal, DateTimeOffset AuthenticationExpiresAt);
public sealed record RecordingPresence(string Version, IReadOnlyList<RecordingPresenceActor> Actors);
public interface IRecordingPresence
{
    Task<RecordingPresence> ReadAsync(Guid appointmentId, bool requireLiveAuthorization, CancellationToken ct);
}
public sealed record RecordingCaptureView(Guid Id, Guid AppointmentId, string State, DateTimeOffset LeaseUntil,
    DateTimeOffset EndsAt, DateTimeOffset? UploadUntil, int Chunks, long Bytes, bool IsRecorder, DateTimeOffset ServerNow = default);
public interface IAppointmentRecordingCaptureService
{
    Task<RecordingCaptureView> StartAsync(Guid userId, Guid appointmentId, Guid operationId, Guid consentId, string connectionId, CancellationToken ct);
    Task<RecordingCaptureView?> StatusOfficeAsync(Guid memberId, Guid appointmentId, CancellationToken ct);
    Task<RecordingCaptureView?> StatusPortalAsync(Guid clientId, Guid contactId, Guid appointmentId, CancellationToken ct);
    Task<RecordingCaptureView> HeartbeatAsync(Guid userId, Guid captureId, CancellationToken ct);
    Task<RecordingCaptureView> SealAsync(Guid userId, Guid captureId, CancellationToken ct);
    Task AppendAsync(Guid userId, Guid captureId, int sequence, string hash, Stream body, CancellationToken ct);
    Task CompleteAsync(Guid userId, Guid captureId, int chunks, long bytes, string manifestHash, CancellationToken ct);
    Task InterruptAsync(Guid userId, Guid captureId, CancellationToken ct);
    Task RevalidateAsync(CancellationToken ct);
}
