using AccountingOffice.Domain.Accounting;

namespace AccountingOffice.Application.Accounting;

public sealed record AccountingPositionAccount(string Code, string Name, bool IsActive, decimal Balance);

public sealed record AccountingPositionGroup(string Title, IReadOnlyList<AccountingPositionAccount> Accounts, decimal Total);
public sealed record AccountingPositionTotal(string Label, decimal Balance);

public sealed record AccountingPosition(bool HasMonth, IReadOnlyList<AccountingPositionAccount> Assets,
    IReadOnlyList<AccountingPositionAccount> Liabilities, IReadOnlyList<AccountingPositionAccount> Equity,
    decimal UntransferredResult)
{
    public bool HasBalances => Assets.Count != 0 || Liabilities.Count != 0 || Equity.Count != 0 || UntransferredResult != 0;
    public decimal AssetTotal => Assets.Sum(account => account.Balance);
    public decimal LiabilityTotal => Liabilities.Sum(account => account.Balance);
    public decimal RecordedEquity => Equity.Sum(account => account.Balance);
    public decimal EquityTotal => RecordedEquity + UntransferredResult;
    public decimal LiabilityAndEquityTotal => LiabilityTotal + EquityTotal;
    public decimal Difference => AssetTotal - LiabilityAndEquityTotal;

    public IReadOnlyList<AccountingPositionGroup> GetGroups() =>
    [
        new("Ativo", Assets, AssetTotal),
        new("Passivo", Liabilities, LiabilityTotal),
        new("Contas do patrimônio líquido", Equity, RecordedEquity),
    ];

    public IReadOnlyList<AccountingPositionTotal> GetSummary() =>
    [
        new("Resultado acumulado em contas de receitas, custos e despesas", UntransferredResult),
        new("Patrimônio líquido com resultado", EquityTotal),
        new("Total do passivo e patrimônio líquido com resultado", LiabilityAndEquityTotal),
        new("Diferença em relação ao ativo", Difference),
    ];

    public static AccountingPosition From(TrialBalanceOverview trialBalance)
    {
        var assets = new List<AccountingPositionAccount>();
        var liabilities = new List<AccountingPositionAccount>();
        var equity = new List<AccountingPositionAccount>();
        var untransferredResult = 0m;

        foreach (var account in trialBalance.Accounts)
        {
            var netDebit = account.ClosingNetDebit;
            if (netDebit == 0)
                continue;

            switch ((LedgerAccountGroup)account.AccountGroup)
            {
                case LedgerAccountGroup.Asset:
                    assets.Add(new(account.Code, account.Name, account.IsActive, netDebit));
                    break;
                case LedgerAccountGroup.Liability:
                    liabilities.Add(new(account.Code, account.Name, account.IsActive, -netDebit));
                    break;
                case LedgerAccountGroup.Equity:
                    equity.Add(new(account.Code, account.Name, account.IsActive, -netDebit));
                    break;
                case LedgerAccountGroup.Revenue:
                case LedgerAccountGroup.Expense:
                    untransferredResult -= netDebit;
                    break;
            }
        }

        return new AccountingPosition(trialBalance.HasMonth, assets, liabilities, equity, untransferredResult);
    }
}
