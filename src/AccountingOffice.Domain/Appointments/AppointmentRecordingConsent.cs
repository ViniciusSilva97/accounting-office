using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Appointments;

public enum RecordingConsentState { Pending, Confirmed, Cancelled }
public enum RecordingConsentCancellation { ParticipantDeclined, ParticipantsChanged, AppointmentFinished }
public sealed record RecordingConsentActor(AppointmentActorKind Kind, Guid ActorId, Guid? InvitationId, string Name);

// Preparation only: this aggregate never grants a capture/upload lease or publishes media.
public sealed class AppointmentRecordingConsent : Entity
{
    public const string CurrentPolicyVersion = "recording-browser-v2";
    public const string CurrentPolicyText = "Proposta de gravar áudio, vídeo e tela compartilhada deste atendimento. "
        + "O arquivo ficará privado do escritório, sem publicação automática aos participantes. "
        + "Cada pessoa precisa confirmar por conta própria e pode recusar ou retirar a confirmação, sem perder o atendimento. "
        + "Mudanças nos participantes exigem um novo pedido. A gravação depende da aba do responsável; sua interrupção pode impedir a recuperação do arquivo. "
        + "O envio será privado e ficará aguardando validação, sem reprodução ou download nesta etapa.";
    private readonly List<AppointmentRecordingConfirmation> _participants = [];
    private AppointmentRecordingConsent() { }

    public AppointmentRecordingConsent(Guid id, Appointment appointment, Guid requestedBy,
        IReadOnlyList<RecordingConsentActor> actors, DateTimeOffset now) : base(id)
    {
        if (id == Guid.Empty || requestedBy == Guid.Empty || requestedBy != appointment.AssigneeId)
            throw new DomainAuthorizationException("Somente o responsável pode preparar a gravação.");
        if (appointment.ReceptionAt(now) != AppointmentReceptionState.InProgress || now < appointment.StartsAt)
            throw new DomainValidationException("Prepare a gravação durante o atendimento admitido.");
        if (actors.Count is < 2 or > 4 || actors.Select(a => (a.Kind, a.ActorId)).Distinct().Count() != actors.Count
            || !actors.Any(a => a.Kind == AppointmentActorKind.OfficeMember && a.ActorId == requestedBy && a.InvitationId is null)
            || !actors.Any(a => a.Kind == AppointmentActorKind.ClientContact && a.ActorId == appointment.RequestedById && a.InvitationId is null))
            throw new DomainValidationException("Confira os participantes da gravação.");
        AppointmentId = appointment.Id; OfficeId = appointment.OfficeId; ClientId = appointment.ClientId;
        RequestedById = requestedBy; RequestedAt = now.ToUniversalTime(); ExpiresAt = appointment.EndsAt;
        PolicyVersion = CurrentPolicyVersion; PolicyText = CurrentPolicyText; RosterKey = Roster(actors);
        _participants.AddRange(actors.Select(actor => new AppointmentRecordingConfirmation(this, actor)));
    }

    public Guid AppointmentId { get; private set; }
    public Guid OfficeId { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid RequestedById { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public string PolicyVersion { get; private set; } = "";
    public string PolicyText { get; private set; } = "";
    public string RosterKey { get; private set; } = "";
    public RecordingConsentState State { get; private set; }
    public DateTimeOffset? ConfirmedAt { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public RecordingConsentCancellation? Cancellation { get; private set; }
    public Guid? CancelledMemberId { get; private set; }
    public Guid? CancelledContactId { get; private set; }
    public IReadOnlyList<AppointmentRecordingConfirmation> Participants => _participants;

    public static string Roster(IEnumerable<RecordingConsentActor> actors) => string.Join(";", actors
        .OrderBy(a => a.Kind).ThenBy(a => a.ActorId)
        .Select(a => $"{(int)a.Kind}:{a.ActorId:N}:{a.InvitationId:N}"));

    public bool Confirm(AppointmentActorKind kind, Guid actorId, string policyVersion, DateTimeOffset now)
    {
        var participant = RequireParticipant(kind, actorId);
        if (State == RecordingConsentState.Cancelled || now >= ExpiresAt || now < RequestedAt)
            throw new DomainConflictException("Este pedido não está mais disponível. Atualize a página.");
        if (policyVersion != PolicyVersion)
            throw new DomainConflictException("Leia a versão atual da proposta antes de confirmar.");
        if (!participant.Confirm(now)) return false;
        if (_participants.All(p => p.ConfirmedAt.HasValue)) { State = RecordingConsentState.Confirmed; ConfirmedAt = now.ToUniversalTime(); }
        return true;
    }

    public bool Withdraw(AppointmentActorKind kind, Guid actorId, DateTimeOffset now)
    {
        RequireParticipant(kind, actorId);
        if (!Cancel(RecordingConsentCancellation.ParticipantDeclined, now)) return false;
        if (kind == AppointmentActorKind.OfficeMember) CancelledMemberId = actorId; else CancelledContactId = actorId;
        return true;
    }

    public bool Invalidate(RecordingConsentCancellation reason, DateTimeOffset now)
    {
        if (reason is not (RecordingConsentCancellation.ParticipantsChanged or RecordingConsentCancellation.AppointmentFinished))
            throw new DomainValidationException("Cancelamento automático inválido.");
        return Cancel(reason, now);
    }

    private bool Cancel(RecordingConsentCancellation reason, DateTimeOffset now)
    {
        if (now < RequestedAt) throw new DomainValidationException("Cancelamento inválido.");
        if (State == RecordingConsentState.Cancelled) return false;
        State = RecordingConsentState.Cancelled; CancelledAt = now.ToUniversalTime(); Cancellation = reason; return true;
    }

    private AppointmentRecordingConfirmation RequireParticipant(AppointmentActorKind kind, Guid actorId) =>
        _participants.SingleOrDefault(p => p.Kind == kind && p.ActorId == actorId)
        ?? throw new DomainAuthorizationException("Você não participa deste pedido de gravação.");
}

public sealed class AppointmentRecordingConfirmation : Entity
{
    private AppointmentRecordingConfirmation() { }
    internal AppointmentRecordingConfirmation(AppointmentRecordingConsent request, RecordingConsentActor actor)
    {
        if (!Enum.IsDefined(actor.Kind) || actor.ActorId == Guid.Empty || string.IsNullOrWhiteSpace(actor.Name)
            || actor.Name.Length > 180 || actor.InvitationId == Guid.Empty)
            throw new DomainValidationException("Participante inválido para confirmação.");
        RequestId = request.Id; AppointmentId = request.AppointmentId; OfficeId = request.OfficeId; ClientId = request.ClientId;
        Kind = actor.Kind; InvitationId = actor.InvitationId; Name = actor.Name;
        if (actor.Kind == AppointmentActorKind.OfficeMember) MemberId = actor.ActorId; else ContactId = actor.ActorId;
    }
    public Guid RequestId { get; private set; }
    public Guid AppointmentId { get; private set; }
    public Guid OfficeId { get; private set; }
    public Guid ClientId { get; private set; }
    public AppointmentActorKind Kind { get; private set; }
    public Guid? MemberId { get; private set; }
    public Guid? ContactId { get; private set; }
    public Guid? InvitationId { get; private set; }
    public string Name { get; private set; } = "";
    public DateTimeOffset? ConfirmedAt { get; private set; }
    public Guid ActorId => MemberId ?? ContactId!.Value;
    internal bool Confirm(DateTimeOffset now)
    {
        if (ConfirmedAt.HasValue) return false;
        ConfirmedAt = now.ToUniversalTime(); return true;
    }
}
