using AccountingOffice.Domain.Accounting;

namespace AccountingOffice.Application.Accounting;

public enum CashMovementKind
{
    Inflow,
    Outflow,
    Transfer,
}

public sealed record CashMovementEntry(Guid Id, DateOnly Date, string Description, string AccountCode, decimal Amount,
    CashMovementKind Kind);

public sealed record CashMovementOverview(decimal OpeningBalance, IReadOnlyList<CashMovementEntry> Entries)
{
    public decimal Inflows => Entries.Where(entry => entry.Kind == CashMovementKind.Inflow).Sum(entry => entry.Amount);
    public decimal Outflows => Entries.Where(entry => entry.Kind == CashMovementKind.Outflow).Sum(entry => entry.Amount);
    public decimal Transfers => Entries.Where(entry => entry.Kind == CashMovementKind.Transfer).Sum(entry => entry.Amount);
    public decimal ClosingBalance => OpeningBalance + Inflows - Outflows;

    public static CashMovementOverview From(TrialBalanceOverview trialBalance, IEnumerable<JournalEntry> entries,
        IReadOnlySet<string> selectedCodes)
    {
        var opening = trialBalance.Accounts.Where(account => selectedCodes.Contains(account.Code))
            .Sum(account => account.OpeningNetDebit);
        var movements = new List<CashMovementEntry>();
        foreach (var entry in entries)
        {
            var debit = selectedCodes.Contains(entry.DebitCode);
            var credit = selectedCodes.Contains(entry.CreditCode);
            if (!debit && !credit)
                continue;

            var kind = debit && credit ? CashMovementKind.Transfer : debit ? CashMovementKind.Inflow : CashMovementKind.Outflow;
            movements.Add(new(entry.Id, entry.EntryDate, entry.Description, debit ? entry.DebitCode : entry.CreditCode,
                entry.Amount, kind));
        }

        return new CashMovementOverview(opening, movements);
    }
}
