using AccountingOffice.Domain.Clients;

namespace AccountingOffice.Application.Clients;

internal static class ClientSnapshotFactory
{
    public static ClientSnapshot Create(Client client) => new(
        client.Id,
        client.OfficeId,
        client.EntityType,
        client.TaxId,
        client.LegalName,
        client.TradeName,
        client.ServiceScope,
        client.Status,
        client.StartOfService,
        client.Assignments.Select(
                assignment => new AssignmentSnapshot(
                    assignment.UserId,
                    assignment.AccessLevel))
            .ToArray(),
        client.OnboardingTasks.OrderBy(task => task.CreatedAt)
            .Select(
                task => new OnboardingTaskSnapshot(
                    task.Id,
                    task.Code,
                    task.Title,
                    task.Status,
                    task.DueDate,
                    task.AssignedTo,
                    task.CompletedAt))
            .ToArray(),
        client.Contacts.OrderBy(contact => contact.FullName)
            .Select(
                contact => new ClientContactSnapshot(
                    contact.Id,
                    contact.FullName,
                    contact.Email,
                    contact.Phone,
                    contact.Role,
                    contact.IsActive))
            .ToArray());
}

