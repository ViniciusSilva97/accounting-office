using AccountingOffice.Domain.Accounting;

namespace AccountingOffice.Application.Accounting;

public enum CashMovementKind
{
    Inflow,
    Outflow,
    Transfer,
}

public sealed record CashMovementEntry(Guid Id, DateOnly Date, string Description, string DebitCode, string CreditCode,
    decimal Amount, CashMovementKind Kind, decimal BalanceAfter)
{
    public string AccountCode => Kind == CashMovementKind.Outflow ? CreditCode : DebitCode;
}

public sealed record CashMovementSummaryRow(string Label, decimal Amount);

public sealed record CashBalanceComparison(decimal ReportedBalance, decimal Difference)
{
    public IReadOnlyList<CashMovementSummaryRow> GetRows() =>
    [
        new("Saldo informado", ReportedBalance),
        new("Diferença (contábil menos informado)", Difference),
    ];
}

public sealed record CashMovementOverview(decimal OpeningBalance, IReadOnlyList<CashMovementEntry> Entries)
{
    public decimal Inflows => Entries.Where(entry => entry.Kind == CashMovementKind.Inflow).Sum(entry => entry.Amount);
    public decimal Outflows => Entries.Where(entry => entry.Kind == CashMovementKind.Outflow).Sum(entry => entry.Amount);
    public decimal Transfers => Entries.Where(entry => entry.Kind == CashMovementKind.Transfer).Sum(entry => entry.Amount);
    public decimal ClosingBalance => OpeningBalance + Inflows - Outflows;

    public CashBalanceComparison CompareBalance(decimal reportedBalance) => new(reportedBalance, ClosingBalance - reportedBalance);

    public IReadOnlyList<CashMovementSummaryRow> GetSummary() =>
    [
        new("Saldo de abertura", OpeningBalance),
        new("Entradas", Inflows),
        new("Saídas", Outflows),
        new("Transferências entre as contas selecionadas", Transfers),
        new("Saldo final", ClosingBalance),
    ];

    public static CashMovementOverview From(TrialBalanceOverview trialBalance, IEnumerable<JournalEntry> entries,
        IReadOnlySet<string> selectedCodes, DateOnly? startDate = null, DateOnly? endDate = null)
    {
        var opening = trialBalance.Accounts.Where(account => selectedCodes.Contains(account.Code))
            .Sum(account => account.OpeningNetDebit);
        var balance = opening;
        var movements = new List<CashMovementEntry>();
        foreach (var entry in entries.OrderBy(entry => entry.EntryDate).ThenBy(entry => entry.CreatedAt).ThenBy(entry => entry.Id))
        {
            if (entry.EntryDate > endDate)
                break;

            var debit = selectedCodes.Contains(entry.DebitCode);
            var credit = selectedCodes.Contains(entry.CreditCode);
            if (!debit && !credit)
                continue;

            if (debit != credit)
                balance += debit ? entry.Amount : -entry.Amount;

            if (entry.EntryDate < startDate)
            {
                opening = balance;
                continue;
            }

            var kind = debit && credit ? CashMovementKind.Transfer : debit ? CashMovementKind.Inflow : CashMovementKind.Outflow;
            movements.Add(new(entry.Id, entry.EntryDate, entry.Description, entry.DebitCode, entry.CreditCode, entry.Amount, kind, balance));
        }

        return new CashMovementOverview(opening, movements);
    }
}
