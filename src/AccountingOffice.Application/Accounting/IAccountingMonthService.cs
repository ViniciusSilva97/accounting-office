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

public enum ReportingFramework { Tg1002, Tg1001, Tg1000, Full }

public sealed record FrameworkChange(int Revision, DateOnly EffectiveFrom, string Framework)
{
    public ReportingFramework Model => Enum.Parse<ReportingFramework>(Framework);
}

public sealed record FrameworkTimeline(IReadOnlyList<FrameworkChange> Changes)
{
    public int Revision => Changes.Count == 0 ? 0 : Changes.Max(c => c.Revision);

    public FrameworkChange? At(DateOnly period) => Changes.Where(c => c.EffectiveFrom <= period)
        .OrderByDescending(c => c.EffectiveFrom).ThenByDescending(c => c.Revision).FirstOrDefault();

    public DateOnly? NextAfter(DateOnly period) => Changes.Where(c => c.EffectiveFrom > period)
        .Select(c => (DateOnly?)c.EffectiveFrom).Min();
}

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
    Task<FrameworkTimeline> ReadFrameworksAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct);
    Task SaveFrameworkAsync(Guid actorId, Guid clientId, DateOnly period, int expectedRevision,
        ReportingFramework framework, CancellationToken ct);
    Task<MicroMapping> ReadMicroMappingAsync(Guid actorId, Guid clientId, DateOnly period, ReportingFramework framework, CancellationToken ct);
    Task SaveMicroMappingAsync(Guid actorId, Guid clientId, DateOnly period, int expectedRevision,
        IReadOnlyDictionary<string, MicroLine> lines, ReportingFramework framework, CancellationToken ct);
    Task ReviewAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct);
}
