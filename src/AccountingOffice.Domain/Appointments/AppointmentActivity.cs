using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Appointments;

public enum AppointmentActivityType { Requested = 0, Confirmed = 1, Cancelled = 2, Arrived = 3, Admitted = 4, Finished = 5 }

public sealed class AppointmentActivity : Entity
{
    private AppointmentActivity() { }

    public AppointmentActivity(Appointment appointment, Guid actorId, AppointmentActorKind kind,
        AppointmentActivityType type, DateTimeOffset now)
    {
        if (actorId == Guid.Empty || !Enum.IsDefined(kind) || !Enum.IsDefined(type))
            throw new DomainValidationException("Autor ou evento de agendamento inválido.");
        if (kind == AppointmentActorKind.ClientContact && actorId != appointment.RequestedById)
            throw new DomainAuthorizationException("O contato não é o solicitante deste atendimento.");
        if ((type == AppointmentActivityType.Requested && kind != AppointmentActorKind.ClientContact)
            || (type == AppointmentActivityType.Confirmed && kind != AppointmentActorKind.OfficeMember)
            || (type == AppointmentActivityType.Requested && appointment.Status != AppointmentStatus.Pending)
            || (type == AppointmentActivityType.Confirmed && appointment.Status != AppointmentStatus.Confirmed)
            || (type == AppointmentActivityType.Cancelled && appointment.Status != AppointmentStatus.Cancelled)
            || (type == AppointmentActivityType.Confirmed && actorId != appointment.ConfirmedById)
            || (type == AppointmentActivityType.Cancelled && (actorId != appointment.CancelledById || kind != appointment.CancelledByKind))
            || (type == AppointmentActivityType.Arrived && (kind != AppointmentActorKind.ClientContact || !appointment.ArrivedAt.HasValue))
            || (type == AppointmentActivityType.Admitted && (kind != AppointmentActorKind.OfficeMember
                || !appointment.AdmittedAt.HasValue || actorId != appointment.AdmittedById))
            || (type == AppointmentActivityType.Finished && (kind != AppointmentActorKind.OfficeMember
                || !appointment.FinishedAt.HasValue || actorId != appointment.FinishedById)))
            throw new DomainValidationException("O evento não corresponde à situação do agendamento.");
        AppointmentId = appointment.Id;
        if (kind == AppointmentActorKind.ClientContact) ContactId = actorId;
        else MemberId = actorId;
        Type = type;
        OccurredAt = now.ToUniversalTime();
    }

    public Guid AppointmentId { get; private set; }
    public Guid? MemberId { get; private set; }
    public Guid? ContactId { get; private set; }
    public AppointmentActivityType Type { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
    public AppointmentActorKind ActorKind => MemberId.HasValue ? AppointmentActorKind.OfficeMember : AppointmentActorKind.ClientContact;
    public Guid ActorId => MemberId ?? ContactId!.Value;
}

