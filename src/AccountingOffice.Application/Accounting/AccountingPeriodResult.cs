using AccountingOffice.Domain.Accounting;

namespace AccountingOffice.Application.Accounting;

public sealed record PeriodResultAccount(string Code, string Name, bool IsActive, decimal Amount);

public sealed record PeriodResultSummaryRow(string Label, decimal Current, decimal? Previous)
{
    public decimal? Variation => Current - Previous;
}

public sealed record AccountingPeriodResult(bool HasMonth, IReadOnlyList<PeriodResultAccount> Revenues,
    IReadOnlyList<PeriodResultAccount> CostsAndExpenses)
{
    public decimal RevenueTotal => Revenues.Sum(account => account.Amount);
    public decimal CostAndExpenseTotal => CostsAndExpenses.Sum(account => account.Amount);
    public decimal NetResult => RevenueTotal - CostAndExpenseTotal;

    public IReadOnlyList<PeriodResultSummaryRow> GetSummary(AccountingPeriodResult? previous) =>
    [
        new("Receitas", RevenueTotal, previous?.RevenueTotal),
        new("Custos e despesas", CostAndExpenseTotal, previous?.CostAndExpenseTotal),
        new("Resultado", NetResult, previous?.NetResult),
    ];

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

public sealed record IncomeStatementPreview(decimal Sales, decimal Services, decimal MerchandiseCost,
    decimal AdministrativeExpenses, IReadOnlyList<PeriodResultAccount> Unmapped)
{
    public decimal? GrossResult => Unmapped.Count == 0 ? Sales + Services - MerchandiseCost : null;

    public static IncomeStatementPreview From(AccountingPeriodResult result)
    {
        decimal sales = 0, services = 0, cost = 0, expenses = 0;
        var unmapped = new List<PeriodResultAccount>();
        foreach (var account in result.Revenues)
        {
            switch (account.Code, account.Name)
            {
                case ("4.01", "Receitas de vendas"): sales += account.Amount; break;
                case ("4.02", "Receitas de serviços"): services += account.Amount; break;
                default: unmapped.Add(account); break;
            }
        }

        foreach (var account in result.CostsAndExpenses)
        {
            switch (account.Code, account.Name)
            {
                case ("5.01", "Custo das mercadorias vendidas"): cost += account.Amount; break;
                case ("5.02", "Despesas administrativas"): expenses += account.Amount; break;
                default: unmapped.Add(account); break;
            }
        }

        return new(sales, services, cost, expenses, unmapped);
    }
}
