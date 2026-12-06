using AccountingOffice.Domain.ServiceRequests;

namespace AccountingOffice.Application.ServiceRequests;

public interface IAdmissionReviewService
{
    Task SetAsync(AdmissionReviewCommand command, CancellationToken cancellationToken);
}

public sealed record AdmissionReviewCommand(
    Guid ActorId,
    Guid ClientId,
    Guid RequestId,
    AdmissionChecklistItem Item,
    bool Reviewed);
