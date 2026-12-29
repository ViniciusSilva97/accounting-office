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

public enum ResultCategory { Operating, Investing, Financing, IncomeTaxes, Discontinued }

public sealed record ClassifiedAccount(string Code, string Name, decimal Effect, ResultCategory? Category);

public sealed record ClassifiedResult(decimal Operating, decimal Investing, decimal Financing,
    decimal IncomeTaxes, decimal Discontinued, int Pending)
{
    public decimal? OperatingProfit => Pending == 0 ? Operating : null;
    public decimal? BeforeFinancingAndTaxes => OperatingProfit + Investing;
    public decimal? ContinuingProfit => BeforeFinancingAndTaxes + Financing + IncomeTaxes;
    public decimal? NetProfit => ContinuingProfit + Discontinued;

    public static (string Label, decimal? Current, decimal? Prior)[] Summary(ClassifiedResult current, ClassifiedResult? prior) =>
    [
        ("Resultado operacional", current.OperatingProfit, prior?.OperatingProfit),
        ("Investimento", current.Investing, prior?.Investing),
        ("Resultado antes de financiamento e tributos sobre o lucro", current.BeforeFinancingAndTaxes, prior?.BeforeFinancingAndTaxes),
        ("Financiamento", current.Financing, prior?.Financing),
        ("Tributos sobre o lucro", current.IncomeTaxes, prior?.IncomeTaxes),
        ("Resultado das operações continuadas", current.ContinuingProfit, prior?.ContinuingProfit),
        ("Operações descontinuadas", current.Discontinued, prior?.Discontinued),
        ("Resultado do período", current.NetProfit, prior?.NetProfit)
    ];

    public static string Label(ResultCategory? category) => category switch
    {
        ResultCategory.Operating => "Operacional",
        ResultCategory.Investing => "Investimento",
        ResultCategory.Financing => "Financiamento",
        ResultCategory.IncomeTaxes => "Tributos sobre o lucro",
        ResultCategory.Discontinued => "Operações descontinuadas",
        _ => "Sem categoria"
    };

    public static IReadOnlyList<ClassifiedAccount> Accounts(AccountingPeriodResult result,
        IReadOnlyDictionary<string, ResultCategory> categories)
    {
        ClassifiedAccount Map(PeriodResultAccount account, decimal effect) =>
            new(account.Code, account.Name, effect,
                categories.TryGetValue(account.Code, out var category) && Enum.IsDefined(category) ? category : null);

        return result.Revenues.Select(account => Map(account, account.Amount))
            .Concat(result.CostsAndExpenses.Select(account => Map(account, -account.Amount)))
            .OrderBy(account => account.Category).ThenBy(account => account.Code, StringComparer.Ordinal).ToArray();
    }

    public static ClassifiedResult From(AccountingPeriodResult result,
        IReadOnlyDictionary<string, ResultCategory> categories)
    {
        var totals = new Dictionary<ResultCategory, decimal>();
        var pending = 0;
        foreach (var account in Accounts(result, categories))
        {
            if (account.Category is { } category)
                totals[category] = totals.GetValueOrDefault(category) + account.Effect;
            else
                pending++;
        }

        return new(totals.GetValueOrDefault(ResultCategory.Operating),
            totals.GetValueOrDefault(ResultCategory.Investing), totals.GetValueOrDefault(ResultCategory.Financing),
            totals.GetValueOrDefault(ResultCategory.IncomeTaxes), totals.GetValueOrDefault(ResultCategory.Discontinued), pending);
    }
}
