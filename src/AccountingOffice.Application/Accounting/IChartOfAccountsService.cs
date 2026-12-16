using AccountingOffice.Domain.Accounting;

namespace AccountingOffice.Application.Accounting;

public interface IChartOfAccountsService
{
    Task<IReadOnlyList<LedgerAccount>> ListAsync(Guid actorId, Guid clientId, CancellationToken ct);
    Task CreateAsync(Guid actorId, Guid clientId, string? code, string? name, LedgerAccountGroup group, CancellationToken ct);
    Task<int> AddStarterAccountsAsync(Guid actorId, Guid clientId, CancellationToken ct);
    Task SetActiveAsync(Guid actorId, Guid clientId, string? code, bool active, CancellationToken ct);
}
