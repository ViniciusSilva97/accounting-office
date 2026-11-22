using AccountingOffice.Domain.Routines;

namespace AccountingOffice.Application.Routines;

public sealed record FiscalDependencyRow(FiscalRoutineDependency Link, bool PrerequisiteComplete,
    string CreatedBy, string? CancelledBy);
public sealed record FiscalDependencies(string ClientName, bool CanChange, int BlockedCount,
    IReadOnlyList<FiscalDependencyRow> Rows, int Page, bool HasNext);

public interface IFiscalRoutineDependencyService
{
    Task<FiscalDependencies> ReadDependenciesAsync(Guid actorId, Guid clientId, DateOnly period, int page, CancellationToken ct);
    Task AddDependencyAsync(Guid actorId, Guid clientId, DateOnly period, Guid id,
        DateOnly prerequisitePeriod, string reason, CancellationToken ct);
    Task CancelDependencyAsync(Guid actorId, Guid clientId, DateOnly period, Guid id, string reason, CancellationToken ct);
}
