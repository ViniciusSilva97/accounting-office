using AccountingOffice.Application.Documents;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.ServiceRequests;

namespace AccountingOffice.Application.Portal;

public sealed class GetPortalDashboardHandler(
    ListPortalServiceRequestsHandler listRequests,
    ListPortalDocumentsHandler listDocuments)
{
    public async Task<PortalDashboardSnapshot> HandleAsync(
        Guid clientId,
        Guid contactId,
        CancellationToken cancellationToken)
    {
        var requests = await listRequests.HandleAsync(clientId, contactId, cancellationToken);
        var documents = await listDocuments.HandleAsync(clientId, contactId, cancellationToken);

        var activeRequests = requests
            .Where(request => request.Status is not ServiceRequestStatus.Resolved
                and not ServiceRequestStatus.Cancelled)
            .ToArray();
        var documentsInProgress = documents
            .Where(document => document.Status != ClientDocumentStatus.Delivered)
            .ToArray();

        return new PortalDashboardSnapshot(
            activeRequests.Length,
            activeRequests.Count(request => request.Status == ServiceRequestStatus.WaitingClient),
            documentsInProgress.Length,
            documents.Count(document => document.Status == ClientDocumentStatus.Delivered),
            activeRequests
                .OrderByDescending(request => request.Status == ServiceRequestStatus.WaitingClient)
                .ThenByDescending(request => request.Priority)
                .ThenByDescending(request => request.UpdatedAt)
                .Take(5)
                .ToArray(),
            documents
                .OrderBy(document => document.Status == ClientDocumentStatus.Delivered)
                .ThenByDescending(document => document.UpdatedAt)
                .Take(5)
                .ToArray());
    }
}

