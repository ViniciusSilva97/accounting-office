using AccountingOffice.Domain.Appointments;

namespace AccountingOffice.Application.Appointments;

public sealed record RecordingConfirmationRow(string Name, AppointmentActorKind Kind, bool IsMe, DateTimeOffset? ConfirmedAt);
public sealed record RecordingConsentOverview(Guid AppointmentId, bool IsHost, Guid? RequestId,
    RecordingConsentState? State, string PolicyVersion, string PolicyText, bool IsCurrent,
    IReadOnlyList<RecordingConfirmationRow> Participants)
{
    // A confirmed preparation request is never a media capability.
    public bool CanCapture => false;
}

public interface IAppointmentRecordingConsentService
{
    Task<RecordingConsentOverview> ReadConsentOfficeAsync(Guid actorId, Guid appointmentId, CancellationToken ct);
    Task<RecordingConsentOverview> ReadConsentPortalAsync(Guid clientId, Guid actorId, Guid appointmentId, CancellationToken ct);
    Task RequestConsentAsync(Guid actorId, Guid appointmentId, Guid operationId, CancellationToken ct);
    Task ConfirmConsentOfficeAsync(Guid actorId, Guid appointmentId, Guid requestId, string policyVersion, CancellationToken ct);
    Task ConfirmConsentPortalAsync(Guid clientId, Guid actorId, Guid appointmentId, Guid requestId, string policyVersion, CancellationToken ct);
    Task WithdrawConsentOfficeAsync(Guid actorId, Guid appointmentId, Guid requestId, CancellationToken ct);
    Task WithdrawConsentPortalAsync(Guid clientId, Guid actorId, Guid appointmentId, Guid requestId, CancellationToken ct);
}
