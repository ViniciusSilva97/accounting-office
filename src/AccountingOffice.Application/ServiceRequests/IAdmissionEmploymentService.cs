using AccountingOffice.Domain.ServiceRequests;

namespace AccountingOffice.Application.ServiceRequests;

public interface IAdmissionEmploymentService
{
    Task<AdmissionEmploymentWorkspace> ReadAsync(Guid actorId, Guid clientId, CancellationToken cancellationToken);
    Task<bool> RegisterAsync(AdmissionEmploymentCommand command, CancellationToken cancellationToken);
    Task RecordExternalAsync(AdmissionExternalCommand command, CancellationToken cancellationToken);
}

public sealed record AdmissionEmploymentCommand(Guid ActorId, Guid ClientId, Guid RequestId, Guid? WorkerId);

public sealed record AdmissionExternalCommand(
    Guid ActorId, Guid ClientId, Guid RequestId, int ExpectedVersion, ExternalAdmissionStatus Status, string? Reference);

public sealed record PayrollWorkerOption(Guid Id, string Name);

public sealed record PayrollEmploymentSnapshot(
    Guid RequestId, string WorkerName, ExternalAdmissionStatus ExternalStatus, int ExternalVersion, string? ExternalReference);

public sealed record AdmissionEmploymentWorkspace(
    IReadOnlyList<PayrollWorkerOption> Workers,
    IReadOnlyDictionary<Guid, PayrollEmploymentSnapshot> ByRequest);
