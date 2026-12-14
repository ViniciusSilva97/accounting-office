using AccountingOffice.Domain.ServiceRequests;

namespace AccountingOffice.Application.ServiceRequests;

public interface IAdmissionEmploymentService
{
    Task<AdmissionEmploymentWorkspace> ReadAsync(Guid actorId, Guid clientId, CancellationToken cancellationToken);
    Task<bool> RegisterAsync(AdmissionEmploymentCommand command, CancellationToken cancellationToken);
    Task RecordExternalAsync(AdmissionExternalCommand command, CancellationToken cancellationToken);
    Task RecordReceiptAsync(AdmissionReceiptCommand command, CancellationToken cancellationToken);
    Task<bool> RecordReceiptDeliveryAsync(AdmissionReceiptDeliveryCommand command, CancellationToken cancellationToken);
    Task<IReadOnlyList<PayrollJobChangeSnapshot>> ListJobChangesAsync(Guid actorId, Guid clientId, CancellationToken cancellationToken);
    Task<bool> PlanJobChangeAsync(PlanPayrollJobChangeCommand command, CancellationToken cancellationToken);
    Task<bool> ConfirmJobChangeAsync(ConfirmPayrollJobChangeCommand command, CancellationToken cancellationToken);
    Task<bool> CancelJobChangeAsync(CancelPayrollJobChangeCommand command, CancellationToken cancellationToken);
    Task<IReadOnlyList<PayrollVacationSnapshot>> ListVacationsAsync(Guid actorId, Guid clientId, CancellationToken cancellationToken);
    Task<bool> PlanVacationAsync(PlanPayrollVacationCommand command, CancellationToken cancellationToken);
    Task<bool> ConfirmVacationAsync(ConfirmPayrollVacationCommand command, CancellationToken cancellationToken);
    Task<bool> CancelVacationAsync(CancelPayrollVacationCommand command, CancellationToken cancellationToken);
    Task<IReadOnlyList<PayrollAbsenceSnapshot>> ListAbsencesAsync(
        Guid actorId, Guid clientId, Guid requestId, CancellationToken cancellationToken);
    Task<bool> StartAbsenceAsync(StartPayrollAbsenceCommand command, CancellationToken cancellationToken);
    Task<bool> CloseAbsenceAsync(ClosePayrollAbsenceCommand command, CancellationToken cancellationToken);
    Task<bool> RecordTerminationAsync(RecordPayrollTerminationCommand command, CancellationToken cancellationToken);
}

public sealed record AdmissionEmploymentCommand(Guid ActorId, Guid ClientId, Guid RequestId, Guid? WorkerId);

public sealed record AdmissionExternalCommand(
    Guid ActorId, Guid ClientId, Guid RequestId, int ExpectedVersion, ExternalAdmissionStatus Status, string? Reference);

public sealed record AdmissionReceiptCommand(Guid ActorId, Guid ClientId, Guid RequestId, Guid VersionId, Guid? ExpectedVersionId);

public sealed record AdmissionReceiptDeliveryCommand(
    Guid ActorId, Guid ClientId, Guid RequestId, Guid VersionId, AdmissionReceiptDeliveryData Delivery);

public sealed record PlanPayrollJobChangeCommand(
    Guid ActorId, Guid ClientId, Guid RequestId, string? JobTitle, DateOnly EffectiveDate);

public sealed record ConfirmPayrollJobChangeCommand(
    Guid ActorId, Guid ClientId, Guid RequestId, DateOnly EffectiveDate, int Revision, string? Reference);

public sealed record CancelPayrollJobChangeCommand(
    Guid ActorId, Guid ClientId, Guid RequestId, DateOnly EffectiveDate, int Revision, string? Reason);

public sealed record PayrollJobChangeSnapshot(
    Guid EmploymentRequestId, DateOnly EffectiveDate, int Revision, string JobTitle,
    DateTimeOffset? CancelledAt, string? CancellationReason)
{
    public DateTimeOffset? ConfirmedAt { get; init; }
    public string? ConfirmationReference { get; init; }
}

public sealed record PlanPayrollVacationCommand(
    Guid ActorId, Guid ClientId, Guid RequestId, DateOnly StartDate, DateOnly EndDate);

public sealed record ConfirmPayrollVacationCommand(
    Guid ActorId, Guid ClientId, Guid RequestId, Guid VacationId, string? Reference);

public sealed record CancelPayrollVacationCommand(
    Guid ActorId, Guid ClientId, Guid RequestId, Guid VacationId, string? Reason);

public sealed record PayrollVacationSnapshot(
    Guid Id, Guid EmploymentRequestId, DateOnly StartDate, DateOnly EndDate,
    DateTimeOffset? CancelledAt, string? CancellationReason)
{
    public DateTimeOffset? ConfirmedAt { get; init; }
    public string? ConfirmationReference { get; init; }
}

public sealed record StartPayrollAbsenceCommand(Guid ActorId, Guid ClientId, Guid RequestId, DateOnly StartDate);

public sealed record ClosePayrollAbsenceCommand(
    Guid ActorId, Guid ClientId, Guid RequestId, Guid AbsenceId, DateOnly LastDay);

public sealed record PayrollAbsenceSnapshot(Guid Id, DateOnly StartDate, DateOnly? LastDay);

public sealed record RecordPayrollTerminationCommand(
    Guid ActorId, Guid ClientId, Guid RequestId, DateOnly LastDay, string? Reference);

public sealed record PayrollWorkerOption(Guid Id, string Name);

public enum AdmissionReceiptDeliveryStatus
{
    AwaitingReceipt,
    PendingDelivery,
    Delivered,
}

public sealed record PayrollEmploymentSnapshot(
    Guid RequestId, string WorkerName, ExternalAdmissionStatus ExternalStatus, int ExternalVersion,
    string? ExternalReference, Guid? ReceiptDocumentId, Guid? ReceiptVersionId, int? ReceiptVersionNumber,
    Guid WorkerId, string JobTitle, DateOnly ExpectedStartDate)
{
    public ServiceRequestStatus RequestStatus { get; init; }
    public DateOnly? TerminationDate { get; init; }
    public DateTimeOffset? TerminationRecordedAt { get; init; }
    public string? TerminationReference { get; init; }
    public bool ReceiptDeliveredInPortal { get; init; }
    public bool ReceiptDeliveredOutsidePortal { get; init; }

    public AdmissionReceiptDeliveryStatus? ReceiptDeliveryStatus
    {
        get
        {
            if (ExternalStatus != ExternalAdmissionStatus.Accepted)
            {
                return null;
            }

            if (ReceiptVersionId is not null && (ReceiptDeliveredInPortal || ReceiptDeliveredOutsidePortal))
            {
                return AdmissionReceiptDeliveryStatus.Delivered;
            }

            if (RequestStatus is ServiceRequestStatus.Resolved or ServiceRequestStatus.Cancelled)
            {
                return null;
            }

            return ReceiptVersionId is null
                ? AdmissionReceiptDeliveryStatus.AwaitingReceipt
                : AdmissionReceiptDeliveryStatus.PendingDelivery;
        }
    }

    public bool HasPendingReceiptDelivery => ReceiptDeliveryStatus is
        AdmissionReceiptDeliveryStatus.AwaitingReceipt or AdmissionReceiptDeliveryStatus.PendingDelivery;
}

public sealed record AdmissionEmploymentWorkspace(
    IReadOnlyList<PayrollWorkerOption> Workers,
    IReadOnlyDictionary<Guid, PayrollEmploymentSnapshot> ByRequest);
