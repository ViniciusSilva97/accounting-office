using AccountingOffice.Domain.Payroll;

namespace AccountingOffice.Application.Payroll;

public interface IClientPayrollMonthService
{
    Task<IReadOnlyList<PayrollMonthSnapshot>> ListAsync(Guid actorId, Guid clientId, CancellationToken cancellationToken);
    Task<bool> OpenAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken cancellationToken);
    Task<bool> RecordProcessingAsync(RecordPayrollProcessingCommand command, CancellationToken cancellationToken);
    Task<bool> AddItemAsync(AddPayrollItemCommand command, CancellationToken cancellationToken);
    Task<bool> ResolveItemAsync(ResolvePayrollItemCommand command, CancellationToken cancellationToken);
    Task<bool> LinkDocumentAsync(LinkPayrollMonthDocumentCommand command, CancellationToken cancellationToken);
    Task<bool> UnlinkDocumentAsync(UnlinkPayrollMonthDocumentCommand command, CancellationToken cancellationToken);
    Task<bool> CloseAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken cancellationToken);
}

public sealed record RecordPayrollProcessingCommand(Guid ActorId, Guid ClientId, DateOnly Period, string? Reference);

public sealed record AddPayrollItemCommand(Guid ActorId, Guid ClientId, DateOnly Period, string? Title);

public sealed record ResolvePayrollItemCommand(Guid ActorId, Guid ClientId, DateOnly Period, Guid ItemId);

public sealed record LinkPayrollMonthDocumentCommand(
    Guid ActorId, Guid ClientId, DateOnly Period, Guid VersionId, PayrollMonthDocumentKind Kind);

public sealed record UnlinkPayrollMonthDocumentCommand(Guid ActorId, Guid ClientId, DateOnly Period, Guid LinkId);

public sealed record PayrollMonthDocumentSnapshot(
    Guid Id, DateOnly Period, Guid DocumentId, Guid VersionId, int VersionNumber, string Title,
    PayrollMonthDocumentKind Kind, string LinkedBy, DateTimeOffset LinkedAt, string? RemovedBy, DateTimeOffset? RemovedAt);

public sealed record PayrollMonthItemSnapshot(
    Guid Id, DateOnly Period, string Title, string OpenedBy, DateTimeOffset OpenedAt,
    string? ResolvedBy, DateTimeOffset? ResolvedAt);

public sealed record PayrollMonthSnapshot(
    DateOnly Period,
    string OpenedBy,
    DateTimeOffset OpenedAt,
    string? ProcessedBy,
    DateTimeOffset? ProcessedAt,
    string? ExternalReference,
    string? ClosedBy,
    DateTimeOffset? ClosedAt)
{
    public IReadOnlyList<PayrollMonthItemSnapshot> Items { get; init; } = [];
    public IReadOnlyList<PayrollMonthDocumentSnapshot> Documents { get; init; } = [];
    public int OpenItemCount => Items.Count(item => item.ResolvedAt is null);
    public bool IsReadyToClose => ClosedAt is null && ProcessedAt is not null && OpenItemCount == 0;
}
