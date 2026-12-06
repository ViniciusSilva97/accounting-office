namespace AccountingOffice.Application.Payroll;

public interface IClientPayrollMonthService
{
    Task<IReadOnlyList<PayrollMonthSnapshot>> ListAsync(Guid actorId, Guid clientId, CancellationToken cancellationToken);
    Task<bool> OpenAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken cancellationToken);
    Task<bool> RecordProcessingAsync(RecordPayrollProcessingCommand command, CancellationToken cancellationToken);
    Task<bool> AddItemAsync(AddPayrollItemCommand command, CancellationToken cancellationToken);
    Task<bool> ResolveItemAsync(ResolvePayrollItemCommand command, CancellationToken cancellationToken);
}

public sealed record RecordPayrollProcessingCommand(Guid ActorId, Guid ClientId, DateOnly Period, string? Reference);

public sealed record AddPayrollItemCommand(Guid ActorId, Guid ClientId, DateOnly Period, string? Title);

public sealed record ResolvePayrollItemCommand(Guid ActorId, Guid ClientId, DateOnly Period, Guid ItemId);

public sealed record PayrollMonthItemSnapshot(
    Guid Id, DateOnly Period, string Title, string OpenedBy, DateTimeOffset OpenedAt,
    string? ResolvedBy, DateTimeOffset? ResolvedAt);

public sealed record PayrollMonthSnapshot(
    DateOnly Period,
    string OpenedBy,
    DateTimeOffset OpenedAt,
    string? ProcessedBy,
    DateTimeOffset? ProcessedAt,
    string? ExternalReference)
{
    public IReadOnlyList<PayrollMonthItemSnapshot> Items { get; init; } = [];
}
