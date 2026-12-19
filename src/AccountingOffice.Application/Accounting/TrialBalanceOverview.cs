namespace AccountingOffice.Application.Accounting;

public sealed class TrialBalanceRow
{
    public string Code { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public int AccountGroup { get; init; }
    public bool IsActive { get; init; }
    public decimal OpeningNetDebit { get; init; }
    public decimal Debits { get; init; }
    public decimal Credits { get; init; }
    public decimal ClosingNetDebit => OpeningNetDebit + Debits - Credits;
}

public sealed record TrialBalanceOverview(bool HasMonth, IReadOnlyList<TrialBalanceRow> Accounts)
{
    public decimal OpeningDebits => Accounts.Sum(account => Math.Max(account.OpeningNetDebit, 0));
    public decimal OpeningCredits => Accounts.Sum(account => Math.Max(-account.OpeningNetDebit, 0));
    public decimal Debits => Accounts.Sum(account => account.Debits);
    public decimal Credits => Accounts.Sum(account => account.Credits);
    public decimal ClosingDebits => Accounts.Sum(account => Math.Max(account.ClosingNetDebit, 0));
    public decimal ClosingCredits => Accounts.Sum(account => Math.Max(-account.ClosingNetDebit, 0));
}
