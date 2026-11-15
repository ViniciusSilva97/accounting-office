using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Appointments;

public enum AppointmentReceptionState
{
    NotConfirmed = 0, TooEarly = 1, Ready = 2, Waiting = 3,
    InProgress = 4, Finished = 5, Expired = 6, Cancelled = 7,
}

public sealed partial class Appointment
{
    public const int EarlyArrivalMinutes = 10;
    public DateTimeOffset? ArrivedAt { get; private set; }
    public DateTimeOffset? AdmittedAt { get; private set; }
    public Guid? AdmittedById { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }
    public Guid? FinishedById { get; private set; }

    public AppointmentReceptionState ReceptionAt(DateTimeOffset now)
    {
        if (Status == AppointmentStatus.Cancelled) return AppointmentReceptionState.Cancelled;
        if (FinishedAt.HasValue) return AppointmentReceptionState.Finished;
        if (Status != AppointmentStatus.Confirmed) return AppointmentReceptionState.NotConfirmed;
        if (now >= EndsAt) return AppointmentReceptionState.Expired;
        if (now < StartsAt.AddMinutes(-EarlyArrivalMinutes)) return AppointmentReceptionState.TooEarly;
        if (AdmittedAt.HasValue) return AppointmentReceptionState.InProgress;
        return ArrivedAt.HasValue ? AppointmentReceptionState.Waiting : AppointmentReceptionState.Ready;
    }

    public bool Arrive(Guid contactId, DateTimeOffset now)
    {
        if (contactId != RequestedById)
            throw new DomainAuthorizationException("Somente o contato solicitante pode registrar a chegada.");
        EnsureOpenReception();
        if (now < StartsAt.AddMinutes(-EarlyArrivalMinutes) || now >= EndsAt)
            throw new DomainValidationException("A recepção abre 10 minutos antes e encerra no fim do horário marcado.");
        if (ArrivedAt.HasValue) return false;
        ArrivedAt = Normalize(now);
        return true;
    }

    public bool Admit(Guid actorId, DateTimeOffset now)
    {
        EnsureAssignee(actorId);
        EnsureOpenReception();
        if (!ArrivedAt.HasValue)
            throw new DomainValidationException("Aguarde o cliente registrar a chegada na recepção.");
        if (now < StartsAt || now < ArrivedAt.Value || now >= EndsAt)
            throw new DomainValidationException("Admita o cliente entre o início e o fim do horário confirmado.");
        if (AdmittedAt.HasValue) return false;
        AdmittedAt = Normalize(now);
        AdmittedById = actorId;
        return true;
    }

    public bool Finish(Guid actorId, DateTimeOffset now)
    {
        EnsureAssignee(actorId);
        if (Status != AppointmentStatus.Confirmed || !AdmittedAt.HasValue)
            throw new DomainValidationException("Somente um atendimento iniciado pode ser encerrado.");
        if (FinishedAt.HasValue) return false;
        if (now < AdmittedAt.Value)
            throw new DomainValidationException("O encerramento não pode anteceder a admissão.");
        FinishedAt = Normalize(now);
        FinishedById = actorId;
        return true;
    }

    private void EnsureOpenReception()
    {
        if (Status != AppointmentStatus.Confirmed || FinishedAt.HasValue)
            throw new DomainValidationException("A recepção exige um agendamento confirmado e ainda não encerrado.");
    }

    private void EnsureAssignee(Guid actorId)
    {
        if (actorId == Guid.Empty || actorId != AssigneeId)
            throw new DomainAuthorizationException("Somente o responsável confirmado pode admitir ou encerrar o atendimento.");
    }
}
