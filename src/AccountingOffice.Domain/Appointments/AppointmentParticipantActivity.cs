using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Appointments;

public enum AppointmentParticipantAction { Invited = 0, Accepted = 1, Admitted = 2, Revoked = 3 }

public sealed class AppointmentParticipantActivity : Entity
{
    private AppointmentParticipantActivity() { }

    public AppointmentParticipantActivity(AppointmentParticipant guest, Guid actorId, AppointmentActorKind kind,
        AppointmentParticipantAction action)
    {
        if (!Enum.IsDefined(action) || !Enum.IsDefined(kind) || actorId == Guid.Empty)
            throw new DomainValidationException("Evento de participante inválido.");
        if (action == AppointmentParticipantAction.Accepted)
        {
            if (actorId != guest.GuestId || kind != guest.Kind || guest.AcceptedAt is null)
                throw new DomainAuthorizationException("O aceite deve ser registrado pelo próprio convidado.");
        }
        else if (kind != AppointmentActorKind.OfficeMember || actorId != guest.InvitedById)
            throw new DomainAuthorizationException("O evento deve ser registrado pelo responsável.");
        var at = action switch
        {
            AppointmentParticipantAction.Invited => guest.InvitedAt,
            AppointmentParticipantAction.Accepted => guest.AcceptedAt,
            AppointmentParticipantAction.Admitted => guest.AdmittedAt,
            _ => guest.RevokedAt,
        };
        if (at is null) throw new DomainValidationException("O evento não corresponde ao estado do convite.");
        ParticipantId = guest.Id; Type = action; OccurredAt = at.Value;
        if (kind == AppointmentActorKind.OfficeMember) MemberId = actorId; else ContactId = actorId;
    }

    public Guid ParticipantId { get; private set; }
    public AppointmentParticipantAction Type { get; private set; }
    public Guid? MemberId { get; private set; }
    public Guid? ContactId { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
}
