using AccountingOffice.Domain.Accounting;
using AccountingOffice.Domain.Documents;

namespace AccountingOffice.Application.Accounting;

public sealed record AccountingMonthDocument(Guid Id, string Title, ClientDocumentStatus Status);
public sealed record AccountingEvidenceOption(Guid VersionId, int VersionNumber, string Title);
public sealed record AccountingEvidenceEntry(AccountingMonthEvidence Evidence, Guid DocumentId, int VersionNumber,
    string LinkedBy, string? RemovedBy);

public sealed record AccountingMonthOverview(AccountingMonth? Month, string? Reviewer,
    IReadOnlyList<AccountingMonthItem> Items, IReadOnlyList<AccountingMonthDocument> Documents)
{
    public IReadOnlyList<AccountingEvidenceOption> EvidenceOptions { get; init; } = [];
    public IReadOnlyList<AccountingEvidenceEntry> Evidence { get; init; } = [];
}

public sealed record JournalOverview(AccountingMonth? Month, IReadOnlyList<JournalEntry> Entries,
    IReadOnlyList<LedgerAccount> Accounts, IReadOnlyList<AccountingMonthEvidence> Evidence)
{
    public JournalAccountBalance? AccountBalance { get; init; }
}

public sealed record JournalEntryDraft(Guid Id, DateOnly Date, string? Description, string? DebitCode,
    string? CreditCode, decimal Amount, Guid? EvidenceId);

public sealed record ResultClassification(int Revision, IReadOnlyDictionary<string, ResultCategory> Categories);

public interface IAccountingMonthService
{
    Task<AccountingMonthOverview> ReadAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct);
    Task OpenAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct);
    Task SetChecklistItemAsync(Guid actorId, Guid clientId, DateOnly period, AccountingChecklist item, bool completed, CancellationToken ct);
    Task AddItemAsync(Guid actorId, Guid clientId, DateOnly period, string? title, CancellationToken ct);
    Task ResolveItemAsync(Guid actorId, Guid clientId, DateOnly period, Guid itemId, CancellationToken ct);
    Task LinkEvidenceAsync(Guid actorId, Guid clientId, DateOnly period, Guid evidenceId, Guid versionId, CancellationToken ct);
    Task RemoveEvidenceAsync(Guid actorId, Guid clientId, DateOnly period, Guid evidenceId, CancellationToken ct);
    Task<TrialBalanceOverview> ReadTrialBalanceAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct);
    Task<JournalOverview> ReadJournalAsync(Guid actorId, Guid clientId, DateOnly period, string? accountCode, CancellationToken ct);
    Task RecordJournalEntryAsync(Guid actorId, Guid clientId, DateOnly period, JournalEntryDraft draft, CancellationToken ct);
    Task ReverseJournalEntryAsync(Guid actorId, Guid clientId, DateOnly period, Guid originalId,
        DateOnly reversalDate, string? reason, CancellationToken ct);
    Task<ResultClassification> ReadClassificationAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct);
    Task SaveClassificationAsync(Guid actorId, Guid clientId, DateOnly period, int expectedRevision,
        IReadOnlyDictionary<string, ResultCategory> categories, CancellationToken ct);
    Task ReviewAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct);
}
