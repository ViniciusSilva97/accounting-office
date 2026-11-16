using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Appointments;

public sealed partial class AppointmentService
{
    public Task<RecordingConsentOverview> ReadConsentOfficeAsync(Guid actorId, Guid appointmentId, CancellationToken ct) =>
        ReadConsentAsync(null, actorId, AppointmentActorKind.OfficeMember, appointmentId, ct);
    public Task<RecordingConsentOverview> ReadConsentPortalAsync(Guid clientId, Guid actorId, Guid appointmentId, CancellationToken ct) =>
        ReadConsentAsync(clientId, actorId, AppointmentActorKind.ClientContact, appointmentId, ct);

    private async Task<RecordingConsentOverview> ReadConsentAsync(Guid? clientId, Guid actorId, AppointmentActorKind kind, Guid id, CancellationToken ct)
    {
        var room = await ConsentRoomAsync(clientId, actorId, kind, id, ct);
        var actors = await ConsentRosterAsync(id, ct);
        var request = await Context.Set<AppointmentRecordingConsent>().AsNoTracking().Include(row => row.Participants)
            .Where(row => row.AppointmentId == id).OrderByDescending(row => row.State != RecordingConsentState.Cancelled)
            .ThenByDescending(row => row.RequestedAt).ThenByDescending(row => row.Id).FirstOrDefaultAsync(ct);
        if (request is not null && !room.CanManageParticipants && !request.Participants.Any(p => p.Kind == kind && p.ActorId == actorId)) request = null;
        return new(id, room.CanManageParticipants, request?.Id, request?.State,
            request?.PolicyVersion ?? AppointmentRecordingConsent.CurrentPolicyVersion,
            request?.PolicyText ?? AppointmentRecordingConsent.CurrentPolicyText,
            request is not null && ConsentIsCurrent(request, actors),
            request?.Participants.Select(p => new RecordingConfirmationRow(p.Name, p.Kind, p.Kind == kind && p.ActorId == actorId, p.ConfirmedAt)).ToArray() ?? []);
    }

    public async Task RequestConsentAsync(Guid actorId, Guid appointmentId, Guid operationId, CancellationToken ct)
    {
        await using var transaction = await Context.Database.BeginTransactionAsync(ct);
        await AppointmentLocks.ForRequestAsync(Context, appointmentId, ct);
        var room = await RequireOfficeAsync(actorId, appointmentId, ct);
        if (!room.CanManageParticipants) throw new DomainAuthorizationException("Somente o responsável pode preparar a gravação.");
        var actors = await ConsentRosterAsync(appointmentId, ct);
        var item = await LoadRoomAsync(appointmentId, ct);
        // Construct before retry lookup, so malformed IDs and all current gates are always checked.
        var proposed = new AppointmentRecordingConsent(operationId, item, actorId, actors, Clock.UtcNow);
        var existing = await Context.Set<AppointmentRecordingConsent>().AsNoTracking().SingleOrDefaultAsync(row => row.Id == operationId, ct);
        if (existing is not null)
        {
            if (existing.AppointmentId != appointmentId || existing.RequestedById != actorId
                || !ConsentIsCurrent(existing, actors))
                throw new DomainConflictException("Esse pedido não está mais disponível. Atualize para criar outro.");
        }
        else
        {
            var active = await Context.Set<AppointmentRecordingConsent>().Where(row => row.AppointmentId == appointmentId
                && row.State != RecordingConsentState.Cancelled).ToArrayAsync(ct);
            foreach (var request in active)
            {
                await Context.Entry(request).ReloadAsync(ct);
                if (ConsentIsCurrent(request, actors)) { await transaction.CommitAsync(ct); return; }
                request.Invalidate(RecordingConsentCancellation.ParticipantsChanged, Clock.UtcNow);
            }
            // Release the partial unique slot before adding the replacement.
            await Context.SaveChangesAsync(ct);
            Context.Set<AppointmentRecordingConsent>().Add(proposed);
            await Context.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    public Task ConfirmConsentOfficeAsync(Guid actorId, Guid appointmentId, Guid requestId, string policyVersion, CancellationToken ct) =>
        ChangeConsentAsync(null, actorId, AppointmentActorKind.OfficeMember, appointmentId, requestId, policyVersion, false, ct);
    public Task ConfirmConsentPortalAsync(Guid clientId, Guid actorId, Guid appointmentId, Guid requestId, string policyVersion, CancellationToken ct) =>
        ChangeConsentAsync(clientId, actorId, AppointmentActorKind.ClientContact, appointmentId, requestId, policyVersion, false, ct);
    public Task WithdrawConsentOfficeAsync(Guid actorId, Guid appointmentId, Guid requestId, CancellationToken ct) =>
        ChangeConsentAsync(null, actorId, AppointmentActorKind.OfficeMember, appointmentId, requestId, "", true, ct);
    public Task WithdrawConsentPortalAsync(Guid clientId, Guid actorId, Guid appointmentId, Guid requestId, CancellationToken ct) =>
        ChangeConsentAsync(clientId, actorId, AppointmentActorKind.ClientContact, appointmentId, requestId, "", true, ct);

    private async Task ChangeConsentAsync(Guid? clientId, Guid actorId, AppointmentActorKind kind, Guid appointmentId,
        Guid requestId, string policyVersion, bool withdraw, CancellationToken ct)
    {
        await using var transaction = await Context.Database.BeginTransactionAsync(ct);
        await AppointmentLocks.ForRequestAsync(Context, appointmentId, ct);
        await ConsentRoomAsync(clientId, actorId, kind, appointmentId, ct);
        var request = await Context.Set<AppointmentRecordingConsent>().Include(row => row.Participants)
            .SingleOrDefaultAsync(row => row.Id == requestId && row.AppointmentId == appointmentId, ct)
            ?? throw new DomainNotFoundException("Pedido de confirmação não encontrado.");
        await Context.Entry(request).ReloadAsync(ct);
        foreach (var participant in request.Participants) await Context.Entry(participant).ReloadAsync(ct);
        // A current room guest cannot act on an earlier roster to which they never belonged.
        if (!request.Participants.Any(p => p.Kind == kind && p.ActorId == actorId))
            throw new DomainAuthorizationException("Você não participa deste pedido de gravação.");
        if (!withdraw && request.State != RecordingConsentState.Cancelled
            && !ConsentIsCurrent(request, await ConsentRosterAsync(appointmentId, ct)))
        {
            request.Invalidate(RecordingConsentCancellation.ParticipantsChanged, Clock.UtcNow);
            await Context.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
            throw new DomainConflictException("Os participantes mudaram. Aguarde um novo pedido de confirmação.");
        }
        if (withdraw) request.Withdraw(kind, actorId, Clock.UtcNow); else request.Confirm(kind, actorId, policyVersion, Clock.UtcNow);
        await Context.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
    }

    private Task<AppointmentRoomContext> ConsentRoomAsync(Guid? clientId, Guid actorId, AppointmentActorKind kind, Guid id, CancellationToken ct) =>
        kind == AppointmentActorKind.ClientContact ? RequirePortalAsync(clientId!.Value, actorId, id, ct) : RequireOfficeAsync(actorId, id, ct);

    private bool ConsentIsCurrent(AppointmentRecordingConsent request, IReadOnlyList<RecordingConsentActor> actors) =>
        request.State != RecordingConsentState.Cancelled && request.ExpiresAt > Clock.UtcNow
        && request.PolicyVersion == AppointmentRecordingConsent.CurrentPolicyVersion
        && request.RosterKey == AppointmentRecordingConsent.Roster(actors);

    private async Task<IReadOnlyList<RecordingConsentActor>> ConsentRosterAsync(Guid id, CancellationToken ct)
    {
        var item = await LoadRoomAsync(id, ct);
        var client = await clients.GetAsync(item.ClientId, ct) ?? throw new DomainNotFoundException("Empresa não encontrada.");
        var host = await OfficeActorAsync(item.AssigneeId!.Value, ct);
        List<RecordingConsentActor> actors = [new(AppointmentActorKind.OfficeMember, host.Id, null, host.FullName),
            new(AppointmentActorKind.ClientContact, item.RequestedById, null, client.Contacts.Single(c => c.Id == item.RequestedById).FullName)];
        var guests = await Context.Set<AppointmentParticipant>().AsNoTracking().Where(row => row.AppointmentId == id
            && row.RevokedAt == null && row.AcceptedAt != null && row.AdmittedAt != null).ToArrayAsync(ct);
        foreach (var guest in guests)
        {
            try { await RequireGuestEligibleAsync(client, guest.Kind, guest.GuestId, ct); }
            catch (DomainAuthorizationException) { continue; }
            var name = guest.Kind == AppointmentActorKind.ClientContact
                ? client.Contacts.Single(c => c.Id == guest.GuestId).FullName : (await OfficeActorAsync(guest.GuestId, ct)).FullName;
            actors.Add(new(guest.Kind, guest.GuestId, guest.Id, name));
        }
        return actors;
    }

    private async Task InvalidateRecordingConsentsAsync(Guid id, RecordingConsentCancellation reason, CancellationToken ct)
    {
        var requests = await Context.Set<AppointmentRecordingConsent>().Where(row => row.AppointmentId == id
            && row.State != RecordingConsentState.Cancelled).ToArrayAsync(ct);
        foreach (var request in requests)
        {
            await Context.Entry(request).ReloadAsync(ct);
            request.Invalidate(reason, Clock.UtcNow);
        }
    }
}
