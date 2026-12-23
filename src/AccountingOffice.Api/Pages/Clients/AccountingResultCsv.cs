using AccountingOffice.Application.Accounting;

namespace AccountingOffice.Api.Pages.Clients;

internal static class AccountingResultCsv
{
    public static byte[] Create(string clientName, string period, string? previousPeriod, AccountingPeriodResult result,
        AccountingPeriodResult? previous)
    {
        var csv = new AccountingCsvWriter();
        csv.AppendRow("Cliente", "Competência", "Competência anterior", "Seção", "Código", "Conta ou indicador",
            "Valor anterior (R$)", "Valor do mês (R$)", "Variação (R$)");
        var comparisonPeriod = previous is null ? null : previousPeriod;

        foreach (var account in result.Revenues)
            csv.AppendRowWithAmounts([clientName, period, comparisonPeriod, "Receitas", account.Code, account.Name],
                null, account.Amount, null);
        foreach (var account in result.CostsAndExpenses)
            csv.AppendRowWithAmounts([clientName, period, comparisonPeriod, "Custos e despesas", account.Code, account.Name],
                null, account.Amount, null);
        foreach (var row in result.GetSummary(previous))
            csv.AppendRowWithAmounts([clientName, period, comparisonPeriod, "Resumo", null, row.Label],
                row.Previous, row.Current, row.Variation);

        return csv.GetBytes();
    }
}
