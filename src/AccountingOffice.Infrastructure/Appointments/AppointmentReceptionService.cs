using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Infrastructure.Appointments;

public sealed partial class AppointmentService
{
    public async Task ArriveAsync(Guid clientId, Guid contactId, Guid appointmentId, CancellationToken ct)
    {
        var client = await PortalClientAsync(clientId, contactId, ct);
        await using var transaction = await Context.Database.BeginTransactionAsync(ct);
        await AppointmentLocks.ForRequestAsync(Context, appointmentId, ct);
        var item = await LoadForChangeAsync(appointmentId, ct);
        if (item.ClientId != client.Id || item.OfficeId != client.OfficeId)
            throw new DomainAuthorizationException("Você não pode entrar na recepção deste atendimento.");
        var assignee = item.AssigneeId is { } memberId ? await FindMemberAsync(memberId, ct) : null;
        if (assignee is null || !client.CanChange(assignee))
            throw new DomainValidationException("O responsável não está disponível para este atendimento. Converse com o escritório.");
        RequireActiveContact(client, item);
        await RequireConversationAsync(client, item.ConversationId, ct);
        if (item.Arrive(contactId, Clock.UtcNow))
        {
            Audit(item, contactId, AppointmentActorKind.ClientContact, AppointmentActivityType.Arrived);
            await Context.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    public Task AdmitAsync(Guid actorId, Guid appointmentId, CancellationToken ct) =>
        ChangeReceptionAsync(actorId, appointmentId, finish: false, ct);

    public Task FinishAsync(Guid actorId, Guid appointmentId, CancellationToken ct) =>
        ChangeReceptionAsync(actorId, appointmentId, finish: true, ct);

    private async Task ChangeReceptionAsync(Guid actorId, Guid appointmentId, bool finish, CancellationToken ct)
    {
        var actor = await OfficeActorAsync(actorId, ct);
        await using var transaction = await Context.Database.BeginTransactionAsync(ct);
        await AppointmentLocks.ForRequestAsync(Context, appointmentId, ct);
        var item = await LoadForChangeAsync(appointmentId, ct);
        var client = await OfficeClientAsync(actor, item, ct);
        if (!finish)
        {
            RequireActiveContact(client, item);
            await RequireConversationAsync(client, item.ConversationId, ct);
        }
        var changed = finish ? item.Finish(actorId, Clock.UtcNow) : item.Admit(actorId, Clock.UtcNow);
        if (changed)
        {
            if (finish) await InvalidateRecordingConsentsAsync(appointmentId, RecordingConsentCancellation.AppointmentFinished, ct);
            Audit(item, actorId, AppointmentActorKind.OfficeMember,
                finish ? AppointmentActivityType.Finished : AppointmentActivityType.Admitted);
            await Context.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    private static void RequireActiveContact(Client client, Appointment item)
    {
        if (client.Status is not (ClientStatus.Active or ClientStatus.Onboarding)
            || !client.Contacts.Any(contact => contact.Id == item.RequestedById && contact.IsActive))
            throw new DomainValidationException("O cliente ou contato solicitante não está ativo para este atendimento.");
    }
}
