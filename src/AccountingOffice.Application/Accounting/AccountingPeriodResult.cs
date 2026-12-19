using AccountingOffice.Domain.Accounting;

namespace AccountingOffice.Application.Accounting;

public sealed record PeriodResultAccount(string Code, string Name, bool IsActive, decimal Amount);

public sealed record AccountingPeriodResult(bool HasMonth, IReadOnlyList<PeriodResultAccount> Revenues,
    IReadOnlyList<PeriodResultAccount> CostsAndExpenses)
{
    public decimal RevenueTotal => Revenues.Sum(account => account.Amount);
    public decimal CostAndExpenseTotal => CostsAndExpenses.Sum(account => account.Amount);
    public decimal NetResult => RevenueTotal - CostAndExpenseTotal;

    public static AccountingPeriodResult From(TrialBalanceOverview trialBalance)
    {
        var revenues = new List<PeriodResultAccount>();
        var costsAndExpenses = new List<PeriodResultAccount>();
        foreach (var account in trialBalance.Accounts.Where(account => account.Debits != 0 || account.Credits != 0))
        {
            switch ((LedgerAccountGroup)account.AccountGroup)
            {
                case LedgerAccountGroup.Revenue:
                    revenues.Add(new(account.Code, account.Name, account.IsActive, account.Credits - account.Debits));
                    break;
                case LedgerAccountGroup.Expense:
                    costsAndExpenses.Add(new(account.Code, account.Name, account.IsActive, account.Debits - account.Credits));
                    break;
            }
        }

        return new AccountingPeriodResult(trialBalance.HasMonth, revenues, costsAndExpenses);
    }
}
