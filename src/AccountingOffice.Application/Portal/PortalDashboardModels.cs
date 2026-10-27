using AccountingOffice.Application.Documents;
using AccountingOffice.Application.ServiceRequests;

namespace AccountingOffice.Application.Portal;

public sealed record PortalDashboardSnapshot(
    int ActiveRequests,
    int WaitingClientRequests,
    int DocumentsInProgress,
    int DeliveredDocuments,
    IReadOnlyList<ServiceRequestSnapshot> Requests,
    IReadOnlyList<ClientDocumentSnapshot> Documents);

