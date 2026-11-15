using AccountingOffice.Domain.Appointments;

namespace AccountingOffice.Application.Appointments;

public sealed record AppointmentGuestCandidate(Guid Id, string Name);
public sealed record AppointmentGuestRow(Guid Id, AppointmentActorKind Kind, string Name,
    DateTimeOffset InvitedAt, DateTimeOffset? AcceptedAt, DateTimeOffset? AdmittedAt, DateTimeOffset? RevokedAt);
public sealed record AppointmentParticipantOverview(string ClientName, DateTimeOffset StartsAt, DateTimeOffset EndsAt,
    TimeZoneInfo TimeZone, bool IsHost, bool CanChange, bool CanAdmit,
    IReadOnlyList<AppointmentGuestRow> Guests, IReadOnlyList<AppointmentGuestCandidate> Contacts,
    IReadOnlyList<AppointmentGuestCandidate> Members);
public sealed record AppointmentGuestInvitation(Guid AppointmentId, string ClientName, string Subject,
    DateTimeOffset StartsAt, TimeZoneInfo TimeZone, bool CanEnter);

public interface IAppointmentParticipantService
{
    Task<AppointmentParticipantOverview> ReadOfficeAsync(Guid actorId, Guid appointmentId, CancellationToken ct);
    Task<AppointmentParticipantOverview> ReadPortalAsync(Guid clientId, Guid contactId, Guid appointmentId, CancellationToken ct);
    Task<IReadOnlyList<AppointmentGuestInvitation>> ReadMineOfficeAsync(Guid actorId, CancellationToken ct);
    Task<IReadOnlyList<AppointmentGuestInvitation>> ReadMinePortalAsync(Guid clientId, Guid contactId, CancellationToken ct);
    Task InviteAsync(Guid actorId, Guid appointmentId, Guid operationId, AppointmentActorKind kind, Guid guestId, CancellationToken ct);
    Task AcceptOfficeAsync(Guid actorId, Guid appointmentId, Guid invitationId, CancellationToken ct);
    Task AcceptPortalAsync(Guid clientId, Guid contactId, Guid appointmentId, Guid invitationId, CancellationToken ct);
    Task AdmitGuestAsync(Guid actorId, Guid appointmentId, Guid invitationId, CancellationToken ct);
    Task RevokeGuestAsync(Guid actorId, Guid appointmentId, Guid invitationId, CancellationToken ct);
}
