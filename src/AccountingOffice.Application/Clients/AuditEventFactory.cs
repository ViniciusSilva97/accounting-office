using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.Clients;

internal static class AuditEventFactory
{
    public static AuditEvent Create(DomainEvent domainEvent) => domainEvent switch
    {
        ClientRegistered registered => new AuditEvent(
            registered.OfficeId,
            registered.ActorId,
            registered.ClientId,
            "client.registered",
            "clients.client",
            registered.ClientId,
            new { onboarding_tasks_created = registered.OnboardingTasksCreated },
            registered.OccurredAt),
        OnboardingTaskCompleted completed => new AuditEvent(
            completed.OfficeId,
            completed.ActorId,
            completed.ClientId,
            "onboarding.task_completed",
            "onboarding.task",
            completed.TaskId,
            new { code = completed.Code },
            completed.OccurredAt),
        ClientActivated activated => new AuditEvent(
            activated.OfficeId,
            activated.ActorId,
            activated.ClientId,
            "client.activated",
            "clients.client",
            activated.ClientId,
            null,
            activated.OccurredAt),
        ClientContactAdded added => new AuditEvent(
            added.OfficeId,
            added.ActorId,
            added.ClientId,
            "client.contact_added",
            "clients.contact",
            added.ContactId,
            new { role = added.Role.ToString() },
            added.OccurredAt),
        ClientPortalInvitationIssued issued => new AuditEvent(
            issued.OfficeId,
            issued.ActorId,
            issued.ClientId,
            "portal.invitation_issued",
            "clients.portal_invitation",
            issued.InvitationId,
            new { contact_id = issued.ContactId, expires_at = issued.ExpiresAt },
            issued.OccurredAt),
        _ => throw new InvalidOperationException(
            $"Evento de domínio sem mapeamento de auditoria: {domainEvent.GetType().Name}"),
    };
}

