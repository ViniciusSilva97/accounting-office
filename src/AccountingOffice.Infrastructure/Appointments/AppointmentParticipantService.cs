using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Appointments;

public sealed partial class AppointmentService
{
    public async Task<AppointmentParticipantOverview> ReadOfficeAsync(Guid actorId, Guid appointmentId, CancellationToken ct)
    {
        var actor = await OfficeActorAsync(actorId, ct);
        var item = await LoadRoomAsync(appointmentId, ct);
        var client = await OfficeClientAsync(actor, item, ct);
        return await ParticipantOverviewAsync(client, item, actorId, AppointmentActorKind.OfficeMember, ct);
    }

    public async Task<AppointmentParticipantOverview> ReadPortalAsync(Guid clientId, Guid contactId, Guid appointmentId, CancellationToken ct)
    {
        var client = await PortalClientAsync(clientId, contactId, ct);
        var item = await LoadRoomAsync(appointmentId, ct);
        if (item.ClientId != clientId || item.OfficeId != client.OfficeId)
            throw new DomainAuthorizationException("O convite não pertence à sua empresa.");
        return await ParticipantOverviewAsync(client, item, contactId, AppointmentActorKind.ClientContact, ct);
    }

    public async Task<IReadOnlyList<AppointmentGuestInvitation>> ReadMineOfficeAsync(Guid actorId, CancellationToken ct)
    {
        var overview = await ReadOfficeAsync(actorId, ct);
        return await MyGuestInvitationsAsync(overview, actorId, AppointmentActorKind.OfficeMember, ct);
    }

    public async Task<IReadOnlyList<AppointmentGuestInvitation>> ReadMinePortalAsync(Guid clientId, Guid contactId, CancellationToken ct)
    {
        var overview = await ReadPortalAsync(clientId, contactId, ct);
        return await MyGuestInvitationsAsync(overview, contactId, AppointmentActorKind.ClientContact, ct);
    }

    private async Task<IReadOnlyList<AppointmentGuestInvitation>> MyGuestInvitationsAsync(AppointmentOverview overview,
        Guid actorId, AppointmentActorKind kind, CancellationToken ct)
    {
        var ids = overview.Appointments.Select(row => row.Id).ToArray();
        var guests = await Context.Set<AppointmentParticipant>().AsNoTracking()
            .Where(row => ids.Contains(row.AppointmentId) && row.Kind == kind && row.RevokedAt == null
                && (row.ContactId == actorId || row.MemberId == actorId)).ToArrayAsync(ct);
        return guests.Select(guest =>
        {
            var row = overview.Appointments.Single(item => item.Id == guest.AppointmentId);
            return new AppointmentGuestInvitation(row.Id, row.ClientName, row.Subject, row.StartsAt, overview.TimeZone,
                guest.AdmittedAt.HasValue && row.ReceptionState == AppointmentReceptionState.InProgress
                    && row.StartsAt <= Clock.UtcNow);
        }).ToArray();
    }

    private async Task<AppointmentParticipantOverview> ParticipantOverviewAsync(Client client, Appointment item,
        Guid actorId, AppointmentActorKind kind, CancellationToken ct)
    {
        var isHost = kind == AppointmentActorKind.OfficeMember && actorId == item.AssigneeId;
        var guests = await Context.Set<AppointmentParticipant>().AsNoTracking()
            .Where(row => row.AppointmentId == item.Id && (isHost || row.Kind == kind
                && (row.MemberId == actorId || row.ContactId == actorId)))
            .OrderBy(row => row.InvitedAt).ThenBy(row => row.Id).ToArrayAsync(ct);
        if (!isHost && guests.Length == 0) throw new DomainAuthorizationException("Você não foi convidado para este atendimento.");
        var members = await Context.TeamMembers.AsNoTracking().Where(row => row.OfficeId == client.OfficeId).ToArrayAsync(ct);
        var names = members.ToDictionary(row => row.Id, row => row.FullName);
        var rows = guests.Select(row => new AppointmentGuestRow(row.Id, row.Kind,
            row.ContactId is { } contact ? client.Contacts.Single(c => c.Id == contact).FullName : names[row.MemberId!.Value],
            row.InvitedAt, row.AcceptedAt, row.AdmittedAt, row.RevokedAt)).ToArray();
        var open = item.Status == AppointmentStatus.Confirmed && item.FinishedAt == null && Clock.UtcNow < item.EndsAt
            && (client.Status is ClientStatus.Active or ClientStatus.Onboarding);
        return new(client.LegalName, item.StartsAt, item.EndsAt, await ZoneAsync(client.OfficeId, ct), isHost, open,
            open && item.ReceptionAt(Clock.UtcNow) == AppointmentReceptionState.InProgress && item.StartsAt <= Clock.UtcNow,
            rows,
            isHost ? client.Contacts.Where(c => c.IsActive && c.Id != item.RequestedById)
                .Select(c => new AppointmentGuestCandidate(c.Id, c.FullName)).ToArray() : [],
            isHost ? members.Where(m => m.Id != item.AssigneeId && client.CanChange(m))
                .Select(m => new AppointmentGuestCandidate(m.Id, m.FullName)).ToArray() : []);
    }

    public async Task InviteAsync(Guid actorId, Guid appointmentId, Guid operationId, AppointmentActorKind kind, Guid guestId, CancellationToken ct)
    {
        await using var transaction = await Context.Database.BeginTransactionAsync(ct);
        await AppointmentLocks.ForRequestAsync(Context, appointmentId, ct);
        var (item, client) = await ParticipantHostAsync(actorId, appointmentId, ct);
        await RequireGuestEligibleAsync(client, kind, guestId, ct);
        var proposed = new AppointmentParticipant(operationId, item, kind, guestId, actorId, Clock.UtcNow);
        var existing = await Context.Set<AppointmentParticipant>().AsNoTracking().SingleOrDefaultAsync(row => row.Id == operationId, ct);
        if (existing is not null)
        {
            if (existing.AppointmentId != appointmentId || existing.Kind != kind || existing.GuestId != guestId)
                throw new DomainConflictException("Atualize a página antes de convidar outro participante.");
            if (existing.RevokedAt.HasValue) throw new DomainConflictException("Esse convite foi revogado. Atualize para enviar um novo convite.");
        }
        else if (!await Context.Set<AppointmentParticipant>().AnyAsync(row => row.AppointmentId == appointmentId
            && row.Kind == kind && (row.MemberId == guestId || row.ContactId == guestId) && row.RevokedAt == null, ct))
        {
            if (await Context.Set<AppointmentParticipant>().CountAsync(row => row.AppointmentId == appointmentId && row.RevokedAt == null, ct)
                >= AppointmentParticipant.MaximumGuests)
                throw new DomainConflictException("Este atendimento aceita até dois convidados, além do solicitante e do responsável.");
            Context.Set<AppointmentParticipant>().Add(proposed);
            AuditParticipant(proposed, actorId, AppointmentActorKind.OfficeMember, AppointmentParticipantAction.Invited);
            await Context.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    public Task AcceptOfficeAsync(Guid actorId, Guid appointmentId, Guid invitationId, CancellationToken ct) =>
        AcceptGuestAsync(null, actorId, AppointmentActorKind.OfficeMember, appointmentId, invitationId, ct);

    public Task AcceptPortalAsync(Guid clientId, Guid contactId, Guid appointmentId, Guid invitationId, CancellationToken ct) =>
        AcceptGuestAsync(clientId, contactId, AppointmentActorKind.ClientContact, appointmentId, invitationId, ct);

    private async Task AcceptGuestAsync(Guid? clientId, Guid actorId, AppointmentActorKind kind,
        Guid appointmentId, Guid invitationId, CancellationToken ct)
    {
        await using var transaction = await Context.Database.BeginTransactionAsync(ct);
        await AppointmentLocks.ForRequestAsync(Context, appointmentId, ct);
        var item = await LoadForChangeAsync(appointmentId, ct);
        var client = kind == AppointmentActorKind.ClientContact
            ? await PortalClientAsync(clientId!.Value, actorId, ct)
            : await OfficeClientAsync(await OfficeActorAsync(actorId, ct), item, ct);
        if (client.Id != item.ClientId || client.OfficeId != item.OfficeId)
            throw new DomainAuthorizationException("O convite não pertence à sua empresa.");
        if (client.Status is not (ClientStatus.Active or ClientStatus.Onboarding))
            throw new DomainAuthorizationException("A empresa não está disponível para o atendimento.");
        var guest = await LoadGuestAsync(appointmentId, invitationId, ct);
        if (guest.Accept(item, actorId, kind, Clock.UtcNow))
        {
            AuditParticipant(guest, actorId, kind, AppointmentParticipantAction.Accepted);
            await Context.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    public Task AdmitGuestAsync(Guid actorId, Guid appointmentId, Guid invitationId, CancellationToken ct) =>
        ChangeGuestAsync(actorId, appointmentId, invitationId, true, ct);

    public Task RevokeGuestAsync(Guid actorId, Guid appointmentId, Guid invitationId, CancellationToken ct) =>
        ChangeGuestAsync(actorId, appointmentId, invitationId, false, ct);

    private async Task ChangeGuestAsync(Guid actorId, Guid appointmentId, Guid invitationId, bool admit, CancellationToken ct)
    {
        await using var transaction = await Context.Database.BeginTransactionAsync(ct);
        await AppointmentLocks.ForRequestAsync(Context, appointmentId, ct);
        var (item, client) = await ParticipantHostAsync(actorId, appointmentId, ct);
        var guest = await LoadGuestAsync(appointmentId, invitationId, ct);
        if (admit) await RequireGuestEligibleAsync(client, guest.Kind, guest.GuestId, ct);
        if (admit ? guest.Admit(item, actorId, Clock.UtcNow) : guest.Revoke(item, actorId, Clock.UtcNow))
        {
            if (admit || guest.AdmittedAt.HasValue)
                await InvalidateRecordingConsentsAsync(appointmentId, RecordingConsentCancellation.ParticipantsChanged, ct);
            AuditParticipant(guest, actorId, AppointmentActorKind.OfficeMember, admit ? AppointmentParticipantAction.Admitted : AppointmentParticipantAction.Revoked);
            await Context.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    private async Task<(Appointment Item, Client Client)> ParticipantHostAsync(Guid actorId, Guid appointmentId, CancellationToken ct)
    {
        var actor = await OfficeActorAsync(actorId, ct);
        var item = await LoadForChangeAsync(appointmentId, ct);
        var client = await OfficeClientAsync(actor, item, ct);
        if (actorId != item.AssigneeId) throw new DomainAuthorizationException("Somente o responsável pode gerenciar participantes.");
        if (client.Status is not (ClientStatus.Active or ClientStatus.Onboarding))
            throw new DomainAuthorizationException("A empresa não está disponível para o atendimento.");
        return (item, client);
    }

    private async Task RequireGuestEligibleAsync(Client client, AppointmentActorKind kind, Guid guestId, CancellationToken ct)
    {
        if (kind == AppointmentActorKind.ClientContact)
        {
            await PortalClientAsync(client.Id, guestId, ct);
        }
        else if (kind == AppointmentActorKind.OfficeMember)
        {
            client.EnsureCanChange(await OfficeActorAsync(guestId, ct));
        }
        else throw new DomainValidationException("Tipo de participante inválido.");
    }

    private async Task<AppointmentParticipant> LoadGuestAsync(Guid appointmentId, Guid invitationId, CancellationToken ct)
    {
        var guest = await Context.Set<AppointmentParticipant>().SingleOrDefaultAsync(row => row.Id == invitationId
            && row.AppointmentId == appointmentId, ct) ?? throw new DomainNotFoundException("Convite não encontrado.");
        await Context.Entry(guest).ReloadAsync(ct);
        return guest;
    }

    private void AuditParticipant(AppointmentParticipant guest, Guid actorId, AppointmentActorKind kind, AppointmentParticipantAction action) =>
        Context.Set<AppointmentParticipantActivity>().Add(new AppointmentParticipantActivity(guest, actorId, kind, action));
}
