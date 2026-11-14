using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Appointments;

public enum AppointmentStatus { Pending = 0, Confirmed = 1, Cancelled = 2 }
public enum AppointmentActorKind { ClientContact = 0, OfficeMember = 1 }

public sealed partial class Appointment : Entity
{
    public const int DurationMinutes = 30;
    public const int MaximumAdvanceDays = 90;
    private Appointment() { }

    public Appointment(Guid id, Guid officeId, Guid clientId, Guid contactId, Guid conversationId,
        DateTimeOffset startsAt, DateTimeOffset now) : base(id)
    {
        if (new[] { id, officeId, clientId, contactId, conversationId }.Any(value => value == Guid.Empty))
            throw new DomainValidationException("Confira o atendimento e atualize a página para solicitar um horário.");
        if (startsAt <= now || startsAt > now.AddDays(MaximumAdvanceDays))
            throw new DomainValidationException("Escolha um horário futuro dentro dos próximos 90 dias.");
        OfficeId = officeId;
        ClientId = clientId;
        RequestedById = contactId;
        ConversationId = conversationId;
        StartsAt = Normalize(startsAt);
        EndsAt = StartsAt.AddMinutes(DurationMinutes);
        RequestedAt = Normalize(now);
        if (StartsAt <= RequestedAt)
            throw new DomainValidationException("Escolha um horário futuro dentro dos próximos 90 dias.");
    }

    public Guid OfficeId { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid RequestedById { get; private set; }
    public Guid ConversationId { get; private set; }
    public DateTimeOffset StartsAt { get; private set; }
    public DateTimeOffset EndsAt { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public AppointmentStatus Status { get; private set; }
    public Guid? AssigneeId { get; private set; }
    public Guid? ConfirmedById { get; private set; }
    public DateTimeOffset? ConfirmedAt { get; private set; }
    public Guid? CancelledById { get; private set; }
    public AppointmentActorKind? CancelledByKind { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }

    public bool Confirm(Guid actorId, DateTimeOffset now)
    {
        if (actorId == Guid.Empty)
            throw new DomainValidationException("Informe um responsável válido.");
        if (Status == AppointmentStatus.Confirmed)
        {
            if (AssigneeId != actorId) throw new DomainConflictException("O atendimento já foi confirmado por outro responsável.");
            return false;
        }
        if (Status == AppointmentStatus.Cancelled)
            throw new DomainValidationException("O agendamento foi cancelado. Solicite outro horário.");
        if (StartsAt <= now)
            throw new DomainValidationException("O horário solicitado já passou. Solicite outro horário ao cliente.");
        AssigneeId = actorId;
        ConfirmedById = actorId;
        ConfirmedAt = now.ToUniversalTime();
        Status = AppointmentStatus.Confirmed;
        return true;
    }

    public bool Cancel(Guid actorId, AppointmentActorKind actorKind, DateTimeOffset now)
    {
        if (actorId == Guid.Empty || !Enum.IsDefined(actorKind))
            throw new DomainValidationException("Informe um participante válido.");
        if (actorKind == AppointmentActorKind.ClientContact && actorId != RequestedById)
            throw new DomainAuthorizationException("Somente o contato solicitante pode cancelar pelo portal.");
        if (Status == AppointmentStatus.Cancelled) return false;
        if (AdmittedAt.HasValue || FinishedAt.HasValue)
            throw new DomainValidationException("Um atendimento iniciado deve ser encerrado pelo responsável.");
        if (StartsAt <= now)
            throw new DomainValidationException("O horário já começou. Converse com o escritório para reorganizar o atendimento.");
        CancelledById = actorId;
        CancelledByKind = actorKind;
        CancelledAt = now.ToUniversalTime();
        Status = AppointmentStatus.Cancelled;
        return true;
    }

    public bool Matches(Guid officeId, Guid clientId, Guid contactId, Guid conversationId, DateTimeOffset startsAt) =>
        OfficeId == officeId && ClientId == clientId && RequestedById == contactId
        && ConversationId == conversationId && StartsAt == Normalize(startsAt);

    // PostgreSQL stores microseconds; retry matching uses the same precision.
    private static DateTimeOffset Normalize(DateTimeOffset value) =>
        new(value.UtcTicks - value.UtcTicks % 10, TimeSpan.Zero);
}

