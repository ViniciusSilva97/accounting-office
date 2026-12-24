namespace AccountingOffice.Application.Accounting;

public enum MicroLine
{
    Sales, SalesTaxes, Returns, Discounts, PresentValue, Products, Merchandise, Services,
    Selling, Administration, OtherOperations, EquityMethod, FinancialRevenue, FinancialExpense, IncomeTaxes,
    General, Discontinued
}

public sealed record MicroMapping(int Revision, IReadOnlyDictionary<string, MicroLine> Lines);

public sealed record MicroRow(string Label, decimal Amount, bool Total = false);

public sealed record MicroStatement(IReadOnlyList<MicroRow> Rows, IReadOnlyList<string> Pending)
{
    public static string Label(MicroLine line) => line switch
    {
        MicroLine.Sales => "Receita bruta",
        MicroLine.SalesTaxes => "Tributos sobre a receita bruta",
        MicroLine.Returns => "Devoluções e vendas canceladas",
        MicroLine.Discounts => "Descontos incondicionais",
        MicroLine.PresentValue => "Juros do ajuste a valor presente",
        MicroLine.Products => "Custo dos produtos vendidos",
        MicroLine.Merchandise => "Custo das mercadorias vendidas",
        MicroLine.Services => "Custo dos serviços prestados",
        MicroLine.Selling => "Despesas com vendas",
        MicroLine.Administration => "Despesas administrativas",
        MicroLine.OtherOperations => "Outras receitas e despesas operacionais",
        MicroLine.EquityMethod => "Equivalência patrimonial",
        MicroLine.FinancialRevenue => "Receitas financeiras",
        MicroLine.FinancialExpense => "Despesas financeiras",
        MicroLine.IncomeTaxes => "IRPJ e CSLL sobre o lucro",
        MicroLine.General => "Despesas gerais",
        MicroLine.Discontinued => "Operações descontinuadas líquidas de tributos",
        _ => throw new ArgumentOutOfRangeException(nameof(line))
    };

    public static bool Supports(ReportingFramework framework, MicroLine line) =>
        Enum.IsDefined(line) && (framework switch
        {
            ReportingFramework.Tg1000 => true,
            ReportingFramework.Tg1001 => line is not (MicroLine.General or MicroLine.Discontinued),
            ReportingFramework.Tg1002 => line is not (MicroLine.General or MicroLine.Discontinued or MicroLine.IncomeTaxes),
            _ => false
        });

    public static MicroStatement From(AccountingPeriodResult result, IReadOnlyDictionary<string, MicroLine> mapping,
        ReportingFramework framework = ReportingFramework.Tg1002)
    {
        var pending = new List<string>();
        var totals = new Dictionary<MicroLine, decimal>();
        void Add(PeriodResultAccount account, decimal effect)
        {
            if (!mapping.TryGetValue(account.Code, out var line) || !Supports(framework, line))
                pending.Add(account.Code);
            else
                totals[line] = totals.GetValueOrDefault(line) + effect;
        }

        // Preserve reversals and debit balances in revenue accounts.
        foreach (var account in result.Revenues)
            Add(account, account.Amount);
        foreach (var account in result.CostsAndExpenses)
            Add(account, -account.Amount);
        if (pending.Count > 0)
            return new([], pending);

        var rows = new List<MicroRow>();
        decimal Group(params MicroLine[] lines)
        {
            decimal sum = 0;
            foreach (var line in lines)
            {
                var amount = totals.GetValueOrDefault(line);
                rows.Add(new(Label(line), amount));
                sum += amount;
            }
            return sum;
        }

        var netSales = Group(MicroLine.Sales, MicroLine.SalesTaxes, MicroLine.Returns,
            MicroLine.Discounts, MicroLine.PresentValue);
        rows.Add(new("Receita líquida", netSales, true));
        var costs = Group(MicroLine.Products, MicroLine.Merchandise, MicroLine.Services);
        rows.Add(new("Total dos custos", costs, true));
        var gross = netSales + costs;
        rows.Add(new("Resultado bruto", gross, true));
        var operations = Group(MicroLine.Selling);
        if (framework == ReportingFramework.Tg1000)
            operations += Group(MicroLine.General);
        operations += Group(MicroLine.Administration, MicroLine.OtherOperations, MicroLine.EquityMethod);
        var operating = gross + operations;
        rows.Add(new("Resultado antes das receitas e despesas financeiras", operating, true));
        var financial = Group(MicroLine.FinancialRevenue, MicroLine.FinancialExpense);
        rows.Add(new("Resultado financeiro", financial, true));
        var profit = operating + financial;
        if (framework is ReportingFramework.Tg1001 or ReportingFramework.Tg1000)
        {
            rows.Add(new("Resultado antes dos tributos sobre o lucro", profit, true));
            profit += Group(MicroLine.IncomeTaxes);
        }
        if (framework == ReportingFramework.Tg1000)
        {
            rows.Add(new("Resultado líquido das operações continuadas", profit, true));
            profit += Group(MicroLine.Discontinued);
        }
        if (profit != result.NetResult)
            throw new InvalidOperationException("A DRE não confere com o resultado mensal.");
        rows.Add(new("Lucro ou prejuízo líquido", profit, true));
        return new(rows, []);
    }
}
