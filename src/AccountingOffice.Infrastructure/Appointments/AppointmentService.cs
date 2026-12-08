using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Offices;
using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Infrastructure.Appointments;

public sealed partial class AppointmentService(AccountingOfficeDbContext db, IClientRepository clients,
    ITeamMemberRepository members, IOfficeRepository offices, GetPortalClientHandler portalClient,
    IApplicationClock clock, IOptions<AppointmentVideoOptions> videoOptions) : IAppointmentService, IAppointmentReceptionService, IAppointmentRoomAccess, IAppointmentParticipantService, IAppointmentRecordingConsentService
{
    private AccountingOfficeDbContext Context => db;
    private IApplicationClock Clock => clock;

    public async Task<AppointmentOverview> ReadPortalAsync(Guid clientId, Guid contactId, CancellationToken ct)
    {
        var client = await PortalClientAsync(clientId, contactId, ct);
        var zone = await ZoneAsync(client.OfficeId, ct);
        var conversations = await db.SupportConversations.AsNoTracking()
            .Where(item => item.OfficeId == client.OfficeId && item.ClientId == clientId)
            .OrderByDescending(item => item.UpdatedAt).ThenBy(item => item.Id).Take(100)
            .Select(item => new AppointmentConversation(item.Id, item.Subject)).ToArrayAsync(ct);
        return new(zone, await RowsAsync(client.OfficeId, [clientId], ct), conversations);
    }

    public async Task<AppointmentOverview> ReadOfficeAsync(Guid actorId, CancellationToken ct)
    {
        var actor = await OfficeActorAsync(actorId, ct);
        var accessible = await clients.ListAccessibleAsync(actor.OfficeId, actor.Id, actor.Role == TeamRole.Admin, ct);
        return new(await ZoneAsync(actor.OfficeId, ct),
            await RowsAsync(actor.OfficeId, accessible.Select(item => item.Id).ToArray(), ct), []);
    }

    public async Task RequestAsync(Guid clientId, Guid contactId, Guid operationId, Guid conversationId,
        DateTimeOffset startsAt, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await AppointmentLocks.ForRequestAsync(db, operationId, ct);
        var client = await PortalClientAsync(clientId, contactId, ct);
        if (client.Status is not (ClientStatus.Active or ClientStatus.Onboarding))
            throw new DomainValidationException("Converse com o escritório antes de solicitar um atendimento para esta empresa.");
        await RequireConversationAsync(client, conversationId, ct);
        var existing = await db.Set<Appointment>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == operationId, ct);
        if (existing is not null)
        {
            if (!existing.Matches(client.OfficeId, clientId, contactId, conversationId, startsAt))
                throw new DomainConflictException("Atualize a página para solicitar outro horário.");
        }
        else
        {
            var item = new Appointment(operationId, client.OfficeId, clientId, contactId, conversationId, startsAt, clock.UtcNow);
            db.Set<Appointment>().Add(item);
            Audit(item, contactId, AppointmentActorKind.ClientContact, AppointmentActivityType.Requested);
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    public async Task ConfirmAsync(Guid actorId, Guid appointmentId, CancellationToken ct)
    {
        var actor = await OfficeActorAsync(actorId, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await AppointmentLocks.ForRequestAsync(db, appointmentId, ct);
        var item = await LoadForChangeAsync(appointmentId, ct);
        var client = await OfficeClientAsync(actor, item, ct);
        if (client.Status is not (ClientStatus.Active or ClientStatus.Onboarding)
            || !client.Contacts.Any(contact => contact.Id == item.RequestedById && contact.IsActive))
            throw new DomainValidationException("O cliente ou contato solicitante não está ativo para confirmar este atendimento.");
        await RequireConversationAsync(client, item.ConversationId, ct);
        // Lock order is request, then assignee. Cancellation only takes the request lock.
        await AppointmentLocks.ForAssigneeAsync(db, actor.Id, ct);
        if (await db.Set<Appointment>().AsNoTracking().AnyAsync(other => other.Id != item.Id
            && other.OfficeId == actor.OfficeId && other.AssigneeId == actor.Id
            && other.Status == AppointmentStatus.Confirmed && other.StartsAt < item.EndsAt
            && other.EndsAt > item.StartsAt, ct))
            throw new DomainConflictException("Você já tem um atendimento confirmado nesse intervalo.");
        if (item.Confirm(actor.Id, clock.UtcNow))
        {
            Audit(item, actor.Id, AppointmentActorKind.OfficeMember, AppointmentActivityType.Confirmed);
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    public async Task CancelOfficeAsync(Guid actorId, Guid appointmentId, CancellationToken ct)
    {
        var actor = await OfficeActorAsync(actorId, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await AppointmentLocks.ForRequestAsync(db, appointmentId, ct);
        var item = await LoadForChangeAsync(appointmentId, ct);
        await OfficeClientAsync(actor, item, ct);
        if (item.Cancel(actor.Id, AppointmentActorKind.OfficeMember, clock.UtcNow))
        {
            Audit(item, actor.Id, AppointmentActorKind.OfficeMember, AppointmentActivityType.Cancelled);
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    public async Task CancelPortalAsync(Guid clientId, Guid contactId, Guid appointmentId, CancellationToken ct)
    {
        var client = await PortalClientAsync(clientId, contactId, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await AppointmentLocks.ForRequestAsync(db, appointmentId, ct);
        var item = await LoadForChangeAsync(appointmentId, ct);
        if (item.ClientId != clientId || item.OfficeId != client.OfficeId)
            throw new DomainAuthorizationException("Você não pode cancelar este atendimento.");
        if (item.Cancel(contactId, AppointmentActorKind.ClientContact, clock.UtcNow))
        {
            Audit(item, contactId, AppointmentActorKind.ClientContact, AppointmentActivityType.Cancelled);
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    private async Task<Appointment> LoadForChangeAsync(Guid id, CancellationToken ct)
    {
        var item = await db.Set<Appointment>().SingleOrDefaultAsync(row => row.Id == id, ct)
            ?? throw new DomainNotFoundException("Agendamento não encontrado.");
        // A service can be reused inside one scope; the lock must protect fresh state.
        await db.Entry(item).ReloadAsync(ct);
        return item;
    }

    private async Task<Client> PortalClientAsync(Guid clientId, Guid contactId, CancellationToken ct)
    {
        await portalClient.HandleAsync(clientId, contactId, ct);
        var client = await clients.GetAsync(clientId, ct)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        if (!await db.Offices.AnyAsync(office => office.Id == client.OfficeId
                && office.IsActive && office.PortalMeetingsEnabled, ct))
        {
            throw new DomainAuthorizationException("As reuniões estão desativadas no portal deste escritório.");
        }

        return client;
    }

    private Task<TeamMember?> FindMemberAsync(Guid id, CancellationToken ct) => members.GetAsync(id, ct);

    private async Task<TeamMember> OfficeActorAsync(Guid actorId, CancellationToken ct)
    {
        var actor = await FindMemberAsync(actorId, ct);
        if (actor is null || !actor.IsActive) throw new DomainAuthorizationException("Membro do escritório indisponível.");
        return actor;
    }

    private async Task<Client> OfficeClientAsync(TeamMember actor, Appointment item, CancellationToken ct)
    {
        var client = await clients.GetAsync(item.ClientId, ct) ?? throw new DomainNotFoundException("Cliente não encontrado.");
        if (item.OfficeId != actor.OfficeId || item.OfficeId != client.OfficeId)
            throw new DomainAuthorizationException("Você não pode alterar este atendimento.");
        client.EnsureCanChange(actor);
        return client;
    }

    private async Task RequireConversationAsync(Client client, Guid id, CancellationToken ct)
    {
        if (!await db.SupportConversations.AnyAsync(item => item.Id == id && item.OfficeId == client.OfficeId
            && item.ClientId == client.Id, ct))
            throw new DomainAuthorizationException("O atendimento não pertence a esta empresa.");
    }

    private async Task<TimeZoneInfo> ZoneAsync(Guid officeId, CancellationToken ct) =>
        OfficeTimeZoneResolver.Resolve((await offices.GetAsync(officeId, ct)
            ?? throw new DomainNotFoundException("Escritório não encontrado.")).Timezone);

    private async Task<AppointmentRow[]> RowsAsync(Guid officeId, Guid[] clientIds, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var recent = now.AddDays(-7);
        var receptionStarts = now.AddMinutes(Appointment.EarlyArrivalMinutes);
        var rows = await (from item in db.Set<Appointment>().AsNoTracking()
            join client in db.Clients.AsNoTracking() on item.ClientId equals client.Id
            join conversation in db.SupportConversations.AsNoTracking() on item.ConversationId equals conversation.Id
            join member in db.TeamMembers.AsNoTracking() on item.AssigneeId equals (Guid?)member.Id into assigned
            from member in assigned.DefaultIfEmpty()
            where item.OfficeId == officeId && client.OfficeId == officeId && clientIds.Contains(item.ClientId)
                && conversation.OfficeId == officeId && conversation.ClientId == item.ClientId && item.StartsAt >= recent
            orderby item.Status == AppointmentStatus.Confirmed && item.FinishedAt == null
                    && item.EndsAt > now && item.StartsAt <= receptionStarts descending,
                item.Status == AppointmentStatus.Cancelled || item.StartsAt < now, item.StartsAt, item.Id
            select new { Item = item, ClientName = client.LegalName, conversation.Subject,
                AssigneeName = member == null ? null : member.FullName }).Take(100).ToArrayAsync(ct);
        return rows.Select(row => new AppointmentRow(row.Item.Id, row.Item.ClientId, row.ClientName,
            row.Item.ConversationId, row.Subject, row.Item.RequestedById, row.Item.StartsAt, row.Item.EndsAt,
            row.Item.Status, row.AssigneeName, row.Item.AssigneeId, row.Item.ArrivedAt, row.Item.AdmittedAt,
            row.Item.FinishedAt, row.Item.ReceptionAt(now))).ToArray();
    }

    private void Audit(Appointment item, Guid actorId, AppointmentActorKind kind, AppointmentActivityType type) =>
        db.Set<AppointmentActivity>().Add(new AppointmentActivity(item, actorId, kind, type, clock.UtcNow));
}

