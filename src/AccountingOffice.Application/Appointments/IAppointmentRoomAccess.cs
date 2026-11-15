namespace AccountingOffice.Application.Appointments;

public sealed record AppointmentRoomContext(Guid AppointmentId, Guid ClientId, Guid ConversationId,
    string ClientName, DateTimeOffset StartsAt, DateTimeOffset EndsAt, TimeZoneInfo TimeZone,
    bool CanUseVideo = true, bool CanManageParticipants = false);

public interface IAppointmentRoomAccess
{
    Task<AppointmentRoomContext> RequirePortalAsync(Guid clientId, Guid contactId, Guid appointmentId, CancellationToken ct);
    Task<AppointmentRoomContext> RequireOfficeAsync(Guid actorId, Guid appointmentId, CancellationToken ct);

    // Called inside the message transaction, before authorization and receipt lookup.
    // Uses the same lock as admission/finish so a finished room cannot accept a new send.
    Task LockForMessageAsync(Guid appointmentId, CancellationToken ct);
}
