using AccountingOffice.Application.Accounting;

namespace AccountingOffice.Api.Pages.Clients;

internal static class AccountingCashMovementCsv
{
    public static byte[] Create(string clientName, string period, IReadOnlySet<string> selectedCodes,
        CashMovementOverview movement)
    {
        var csv = new AccountingCsvWriter();
        var selection = string.Join(", ", selectedCodes.Order(StringComparer.Ordinal));
        var culture = AccountingJournalModel.BrazilianCulture;
        csv.AppendRow("Cliente", "Competência", "Contas selecionadas", "Seção", "Data", "Histórico ou indicador",
            "Movimento", "Código do débito", "Código do crédito", "Valor (R$)");

        foreach (var row in movement.GetSummary())
            csv.AppendRowWithAmounts([clientName, period, selection, "Resumo", null, row.Label, null, null, null],
                row.Amount);

        foreach (var entry in movement.Entries)
            csv.AppendRowWithAmounts([clientName, period, selection, "Movimento", entry.Date.ToString("dd/MM/yyyy", culture),
                entry.Description, AccountingCashMovementModel.KindLabel(entry.Kind), entry.DebitCode, entry.CreditCode],
                entry.Amount);

        return csv.GetBytes();
    }
}
