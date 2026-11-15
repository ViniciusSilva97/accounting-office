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
        if (item.ClientId != client.Id || item.OfficeId != client.OfficeId || item.RequestedById != contactId)
            throw new DomainAuthorizationException("Você não participa desta sala de atendimento.");
        return await RoomContextAsync(client, item, ct);
    }

    public async Task<AppointmentRoomContext> RequireOfficeAsync(Guid actorId, Guid appointmentId, CancellationToken ct)
    {
        var actor = await OfficeActorAsync(actorId, ct);
        var item = await LoadRoomAsync(appointmentId, ct);
        var client = await OfficeClientAsync(actor, item, ct);
        if (item.AssigneeId != actor.Id)
            throw new DomainAuthorizationException("Somente o responsável designado pode entrar nesta sala.");
        return await RoomContextAsync(client, item, ct);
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
