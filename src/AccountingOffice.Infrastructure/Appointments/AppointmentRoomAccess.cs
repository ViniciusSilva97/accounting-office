using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Appointments;

public sealed partial class AppointmentService
{
    public Task LockForMessageAsync(Guid appointmentId, CancellationToken ct) =>
        AppointmentLocks.ForRequestAsync(Context, appointmentId, ct);

    public async Task<AppointmentRoomContext> RequirePortalAsync(Guid clientId, Guid contactId,
        Guid appointmentId, CancellationToken ct)
    {
        var client = await PortalClientAsync(clientId, contactId, ct);
        var item = await LoadRoomAsync(appointmentId, ct);
        if (item.ClientId != client.Id || item.OfficeId != client.OfficeId)
            throw new DomainAuthorizationException("Você não participa desta sala de atendimento.");
        if (item.RequestedById != contactId) await RequireAdmittedGuestAsync(item.Id, contactId, AppointmentActorKind.ClientContact, ct);
        return (await RoomContextAsync(client, item, ct)) with { CanUseVideo = item.RequestedById == contactId || GroupVideoAvailable };
    }

    public async Task<AppointmentRoomContext> RequireOfficeAsync(Guid actorId, Guid appointmentId, CancellationToken ct)
    {
        var actor = await OfficeActorAsync(actorId, ct);
        var item = await LoadRoomAsync(appointmentId, ct);
        var client = await OfficeClientAsync(actor, item, ct);
        if (item.AssigneeId != actor.Id) await RequireAdmittedGuestAsync(item.Id, actor.Id, AppointmentActorKind.OfficeMember, ct);
        return (await RoomContextAsync(client, item, ct)) with
        { CanUseVideo = item.AssigneeId == actor.Id || GroupVideoAvailable, CanManageParticipants = item.AssigneeId == actor.Id };
    }

    private bool GroupVideoAvailable => videoOptions.Value.Enabled && videoOptions.Value.GroupEnabled;

    private async Task RequireAdmittedGuestAsync(Guid appointmentId, Guid actorId, AppointmentActorKind kind, CancellationToken ct)
    {
        if (!await Context.Set<AppointmentParticipant>().AsNoTracking().AnyAsync(row => row.AppointmentId == appointmentId
            && row.Kind == kind && (row.ContactId == actorId || row.MemberId == actorId)
            && row.AcceptedAt != null && row.AdmittedAt != null && row.RevokedAt == null, ct))
            throw new DomainAuthorizationException("O acesso à sala exige convite aceito e admissão do responsável.");
    }

    private async Task<Appointment> LoadRoomAsync(Guid id, CancellationToken ct) =>
        await Context.Set<Appointment>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct)
        ?? throw new DomainNotFoundException("Agendamento não encontrado.");

    private async Task<AppointmentRoomContext> RoomContextAsync(Client client, Appointment item, CancellationToken ct)
    {
        var now = Clock.UtcNow;
        if (item.ReceptionAt(now) != AppointmentReceptionState.InProgress || now < item.StartsAt)
            throw new DomainAuthorizationException("A sala depende da admissão e só fica disponível durante o horário do atendimento.");
        var assignee = item.AssigneeId is { } memberId ? await FindMemberAsync(memberId, ct) : null;
        if (assignee is null || !client.CanChange(assignee)
            || client.Status is not (ClientStatus.Active or ClientStatus.Onboarding)
            || !client.Contacts.Any(contact => contact.Id == item.RequestedById && contact.IsActive))
            throw new DomainAuthorizationException("Os participantes não estão disponíveis para este atendimento.");
        await RequireConversationAsync(client, item.ConversationId, ct);
        return new(item.Id, item.ClientId, item.ConversationId, client.LegalName,
            item.StartsAt, item.EndsAt, await ZoneAsync(client.OfficeId, ct));
    }
}
