using AccountingOffice.Domain.Accounting;
using AccountingOffice.Domain.Documents;

namespace AccountingOffice.Application.Accounting;

public sealed record AccountingMonthDocument(Guid Id, string Title, ClientDocumentStatus Status);
public sealed record AccountingMonthOverview(AccountingMonth? Month, string? Reviewer,
    IReadOnlyList<AccountingMonthItem> Items, IReadOnlyList<AccountingMonthDocument> Documents);

public interface IAccountingMonthService
{
    Task<AccountingMonthOverview> ReadAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct);
    Task OpenAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct);
    Task SetChecklistItemAsync(Guid actorId, Guid clientId, DateOnly period, AccountingChecklist item, bool completed, CancellationToken ct);
    Task AddItemAsync(Guid actorId, Guid clientId, DateOnly period, string? title, CancellationToken ct);
    Task ResolveItemAsync(Guid actorId, Guid clientId, DateOnly period, Guid itemId, CancellationToken ct);
    Task ReviewAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct);
}
