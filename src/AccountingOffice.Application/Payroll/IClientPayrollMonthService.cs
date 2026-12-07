namespace AccountingOffice.Application.Payroll;

public interface IClientPayrollMonthService
{
    Task<IReadOnlyList<PayrollMonthSnapshot>> ListAsync(Guid actorId, Guid clientId, CancellationToken cancellationToken);
    Task<bool> OpenAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken cancellationToken);
    Task<bool> RecordProcessingAsync(RecordPayrollProcessingCommand command, CancellationToken cancellationToken);
}

public sealed record RecordPayrollProcessingCommand(Guid ActorId, Guid ClientId, DateOnly Period, string? Reference);

public sealed record PayrollMonthSnapshot(
    DateOnly Period,
    string OpenedBy,
    DateTimeOffset OpenedAt,
    string? ProcessedBy,
    DateTimeOffset? ProcessedAt,
    string? ExternalReference);
