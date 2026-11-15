using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Appointments;

public sealed class AppointmentParticipant : Entity
{
    public const int MaximumGuests = 2;
    private AppointmentParticipant() { }

    public AppointmentParticipant(Guid id, Appointment appointment, AppointmentActorKind kind, Guid guestId,
        Guid invitedById, DateTimeOffset now) : base(id)
    {
        if (id == Guid.Empty || guestId == Guid.Empty || !Enum.IsDefined(kind))
            throw new DomainValidationException("Participante inválido.");
        if (appointment.Status != AppointmentStatus.Confirmed || appointment.FinishedAt.HasValue
            || now >= appointment.EndsAt || appointment.ConfirmedAt is null || now < appointment.ConfirmedAt.Value)
            throw new DomainValidationException("Convide participantes para um atendimento confirmado e ainda aberto.");
        if (invitedById == Guid.Empty || invitedById != appointment.AssigneeId)
            throw new DomainAuthorizationException("Somente o responsável pode convidar participantes.");
        if ((kind == AppointmentActorKind.ClientContact && guestId == appointment.RequestedById)
            || (kind == AppointmentActorKind.OfficeMember && guestId == appointment.AssigneeId))
            throw new DomainValidationException("O solicitante e o responsável já participam do atendimento.");
        AppointmentId = appointment.Id; OfficeId = appointment.OfficeId; ClientId = appointment.ClientId;
        Kind = kind;
        if (kind == AppointmentActorKind.ClientContact) ContactId = guestId; else MemberId = guestId;
        InvitedById = invitedById; InvitedAt = now.ToUniversalTime();
    }

    public Guid AppointmentId { get; private set; }
    public Guid OfficeId { get; private set; }
    public Guid ClientId { get; private set; }
    public AppointmentActorKind Kind { get; private set; }
    public Guid? ContactId { get; private set; }
    public Guid? MemberId { get; private set; }
    public Guid InvitedById { get; private set; }
    public DateTimeOffset InvitedAt { get; private set; }
    public DateTimeOffset? AcceptedAt { get; private set; }
    public DateTimeOffset? AdmittedAt { get; private set; }
    public Guid? AdmittedById { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public Guid? RevokedById { get; private set; }
    public Guid GuestId => MemberId ?? ContactId!.Value;

    public bool Accept(Appointment appointment, Guid actorId, AppointmentActorKind kind, DateTimeOffset now)
    {
        if (actorId != GuestId || kind != Kind)
            throw new DomainAuthorizationException("Este convite não pertence a você.");
        EnsureOpen(appointment, now);
        if (RevokedAt.HasValue) throw new DomainAuthorizationException("O convite foi revogado.");
        if (AcceptedAt.HasValue) return false;
        AcceptedAt = now.ToUniversalTime(); return true;
    }

    public bool Admit(Appointment appointment, Guid actorId, DateTimeOffset now)
    {
        EnsureHost(appointment, actorId); EnsureOpen(appointment, now);
        if (RevokedAt.HasValue) throw new DomainValidationException("O convite foi revogado.");
        if (!AcceptedAt.HasValue) throw new DomainValidationException("Aguarde o convidado aceitar o convite.");
        if (appointment.ReceptionAt(now) != AppointmentReceptionState.InProgress || now < appointment.StartsAt)
            throw new DomainValidationException("Inicie o atendimento antes de admitir convidados.");
        if (AdmittedAt.HasValue) return false;
        AdmittedAt = now.ToUniversalTime(); AdmittedById = actorId; return true;
    }

    public bool Revoke(Appointment appointment, Guid actorId, DateTimeOffset now)
    {
        EnsureHost(appointment, actorId); EnsureOpen(appointment, now);
        if (RevokedAt.HasValue) return false;
        RevokedAt = now.ToUniversalTime(); RevokedById = actorId; return true;
    }

    private void EnsureOpen(Appointment appointment, DateTimeOffset now)
    {
        if (appointment.Id != AppointmentId || appointment.OfficeId != OfficeId || appointment.ClientId != ClientId)
            throw new DomainAuthorizationException("O convite não pertence a este atendimento.");
        if (appointment.Status != AppointmentStatus.Confirmed || appointment.FinishedAt.HasValue
            || now >= appointment.EndsAt || now < InvitedAt
            || (AcceptedAt is { } accepted && now < accepted) || (AdmittedAt is { } admitted && now < admitted))
            throw new DomainValidationException("O atendimento não está disponível para alterar participantes.");
    }

    private static void EnsureHost(Appointment appointment, Guid actorId)
    {
        if (actorId == Guid.Empty || actorId != appointment.AssigneeId)
            throw new DomainAuthorizationException("Somente o responsável pode admitir ou remover convidados.");
    }
}
