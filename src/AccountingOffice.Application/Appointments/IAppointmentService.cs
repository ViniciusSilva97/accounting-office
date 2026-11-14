using AccountingOffice.Domain.Appointments;

namespace AccountingOffice.Application.Appointments;

public sealed record AppointmentConversation(Guid Id, string Subject);
public sealed record AppointmentRow(Guid Id, Guid ClientId, string ClientName, Guid ConversationId,
    string Subject, Guid RequestedById, DateTimeOffset StartsAt, DateTimeOffset EndsAt,
    AppointmentStatus Status, string? AssigneeName, Guid? AssigneeId = null,
    DateTimeOffset? ArrivedAt = null, DateTimeOffset? AdmittedAt = null, DateTimeOffset? FinishedAt = null,
    AppointmentReceptionState ReceptionState = AppointmentReceptionState.NotConfirmed);
public sealed record AppointmentOverview(TimeZoneInfo TimeZone, IReadOnlyList<AppointmentRow> Appointments,
    IReadOnlyList<AppointmentConversation> Conversations);

public interface IAppointmentService
{
    Task<AppointmentOverview> ReadPortalAsync(Guid clientId, Guid contactId, CancellationToken ct);
    Task<AppointmentOverview> ReadOfficeAsync(Guid actorId, CancellationToken ct);
    Task RequestAsync(Guid clientId, Guid contactId, Guid operationId, Guid conversationId,
        DateTimeOffset startsAt, CancellationToken ct);
    Task ConfirmAsync(Guid actorId, Guid appointmentId, CancellationToken ct);
    Task CancelOfficeAsync(Guid actorId, Guid appointmentId, CancellationToken ct);
    Task CancelPortalAsync(Guid clientId, Guid contactId, Guid appointmentId, CancellationToken ct);
}

