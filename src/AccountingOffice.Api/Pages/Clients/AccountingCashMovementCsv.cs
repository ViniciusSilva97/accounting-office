using AccountingOffice.Application.Accounting;

namespace AccountingOffice.Api.Pages.Clients;

internal static class AccountingCashMovementCsv
{
    public static byte[] Create(string clientName, string period, IReadOnlySet<string> selectedCodes,
        DateOnly startDate, DateOnly endDate, CashMovementOverview movement, CashBalanceComparison? comparison)
    {
        var csv = new AccountingCsvWriter();
        var selection = string.Join(", ", selectedCodes.Order(StringComparer.Ordinal));
        var culture = AccountingJournalModel.BrazilianCulture;
        var start = startDate.ToString("dd/MM/yyyy", culture);
        var end = endDate.ToString("dd/MM/yyyy", culture);
        csv.AppendRow("Cliente", "Competência", "Data inicial", "Data final", "Contas selecionadas", "Seção", "Data", "Histórico ou indicador",
            "Movimento", "Código do débito", "Código do crédito", "Valor (R$)", "Saldo após movimento (R$)");

        foreach (var row in movement.GetSummary())
            csv.AppendRowWithAmounts([clientName, period, start, end, selection, "Resumo", null, row.Label, null, null, null],
                row.Amount, null);

        if (comparison is not null)
        {
            foreach (var row in comparison.GetRows())
                csv.AppendRowWithAmounts([clientName, period, start, end, selection, "Conferência", null, row.Label, null, null, null],
                    row.Amount, null);
        }

        foreach (var entry in movement.Entries)
            csv.AppendRowWithAmounts([clientName, period, start, end, selection, "Movimento", entry.Date.ToString("dd/MM/yyyy", culture),
                entry.Description, AccountingCashMovementModel.KindLabel(entry.Kind), entry.DebitCode, entry.CreditCode],
                entry.Amount, entry.BalanceAfter);

        return csv.GetBytes();
    }
}
