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
    public decimal OpeningDebit => Math.Max(OpeningNetDebit, 0);
    public decimal OpeningCredit => Math.Max(-OpeningNetDebit, 0);
    public decimal ClosingNetDebit => OpeningNetDebit + Debits - Credits;
    public decimal ClosingDebit => Math.Max(ClosingNetDebit, 0);
    public decimal ClosingCredit => Math.Max(-ClosingNetDebit, 0);
}

public sealed record TrialBalanceOverview(bool HasMonth, IReadOnlyList<TrialBalanceRow> Accounts)
{
    public decimal OpeningDebits => Accounts.Sum(account => account.OpeningDebit);
    public decimal OpeningCredits => Accounts.Sum(account => account.OpeningCredit);
    public decimal Debits => Accounts.Sum(account => account.Debits);
    public decimal Credits => Accounts.Sum(account => account.Credits);
    public decimal ClosingDebits => Accounts.Sum(account => account.ClosingDebit);
    public decimal ClosingCredits => Accounts.Sum(account => account.ClosingCredit);
}
