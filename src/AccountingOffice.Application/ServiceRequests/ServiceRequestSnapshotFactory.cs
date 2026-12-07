using AccountingOffice.Domain.ServiceRequests;

namespace AccountingOffice.Application.ServiceRequests;

internal static class ServiceRequestSnapshotFactory
{
    public static ServiceRequestSnapshot Create(
        ServiceRequest request,
        bool includeInternalMetadata = true) => new(
        request.Id,
        request.ClientId,
        request.CreatedByContactId,
        request.Type,
        request.Priority,
        request.Status,
        request.ApprovalStatus,
        request.Title,
        request.Description,
        request.DueDate,
        request.AssignedTo,
        request.CreatedAt,
        request.UpdatedAt,
        request.ClosedAt,
        request.ApprovalRequestedAt,
        request.ApprovalDecidedAt,
        request.Activities
            .Where(item => includeInternalMetadata
                || item.Type is not (ServiceRequestActivityType.AdmissionReviewed
                    or ServiceRequestActivityType.EmploymentRecorded or ServiceRequestActivityType.ExternalProcessing
                    or ServiceRequestActivityType.AdmissionReceipt or ServiceRequestActivityType.OfficeDecision
                    or ServiceRequestActivityType.ReceiptHandedOff))
            .OrderBy(item => item.OccurredAt)
            .Select(
                item => new ServiceRequestActivitySnapshot(
                    item.Id,
                    item.ActorKind,
                    item.ActorId,
                    item.Type,
                    item.PreviousStatus,
                    item.CurrentStatus,
                    item.Message,
                    item.OccurredAt,
                    item.RelatedDocumentId,
                    includeInternalMetadata ? item.MentionedTeamMemberId : null)
                {
                    RelatedDocumentVersionId = includeInternalMetadata ? item.RelatedDocumentVersionId : null,
                })
            .ToArray(),
        request.DocumentLinks
            .OrderByDescending(item => item.LinkedAt)
            .Select(item => new ServiceRequestDocumentLinkSnapshot(
                item.Id,
                item.DocumentId,
                item.Role,
                item.LinkedByKind,
                item.LinkedByActorId,
                item.LinkedAt,
                item.UnlinkedByKind,
                item.UnlinkedByActorId,
                item.UnlinkedAt))
            .ToArray())
        {
            Kind = request.Kind,
            CreatedByOfficeMemberId = includeInternalMetadata ? request.CreatedByOfficeMemberId : null,
            IntakeChannel = includeInternalMetadata ? request.IntakeChannel : null,
            Admission = includeInternalMetadata
                && request.AdmissionWorkerName is { } workerName
                && request.AdmissionJobTitle is { } jobTitle
                && request.AdmissionExpectedStartDate is { } expectedStartDate
                    ? new AdmissionIntakeData(workerName, jobTitle, expectedStartDate)
                    : null,
            AdmissionReviewedItems = includeInternalMetadata ? request.AdmissionReviewedItems : AdmissionChecklistItem.None,
        };
}

