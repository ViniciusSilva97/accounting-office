using AccountingOffice.Domain.ServiceRequests;

namespace AccountingOffice.Application.ServiceRequests;

internal static class ServiceRequestSnapshotFactory
{
    public static ServiceRequestSnapshot Create(ServiceRequest request) => new(
        request.Id,
        request.ClientId,
        request.CreatedByContactId,
        request.Type,
        request.Priority,
        request.Status,
        request.Title,
        request.Description,
        request.DueDate,
        request.AssignedTo,
        request.CreatedAt,
        request.UpdatedAt,
        request.ClosedAt,
        request.Activities
            .OrderBy(item => item.OccurredAt)
            .Select(
                item => new ServiceRequestActivitySnapshot(
                    item.Id,
                    item.ActorKind,
                    item.ActorId,
                    item.Type,
                    item.PreviousStatus,
                    item.CurrentStatus,
                    item.OccurredAt))
            .ToArray());
}
