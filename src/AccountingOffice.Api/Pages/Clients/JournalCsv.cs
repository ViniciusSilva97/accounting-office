using System.Globalization;
using AccountingOffice.Application.Accounting;
using AccountingOffice.Domain.Accounting;

namespace AccountingOffice.Api.Pages.Clients;

internal static class JournalCsv
{
    private static readonly CultureInfo BrazilianCulture = CultureInfo.GetCultureInfo("pt-BR");

    public static byte[] Create(string clientName, JournalOverview overview, IReadOnlyList<JournalEntry> entries)
    {
        var accounts = overview.Accounts.ToDictionary(account => account.Code, account => account.Name);
        var evidence = overview.Evidence.ToDictionary(item => item.Id);
        var csv = new AccountingCsvWriter();

        csv.AppendRow("Cliente", "Data", "Histórico", "Código do débito", "Conta de débito",
            "Código do crédito", "Conta de crédito", "Valor (R$)", "Tipo", "ID do lançamento", "ID do original",
            "Comprovante", "ID da versão do comprovante");

        foreach (var entry in entries)
        {
            var document = entry.EvidenceId is { } evidenceId ? evidence.GetValueOrDefault(evidenceId) : null;
            csv.AppendRow(clientName, entry.EntryDate.ToString("dd/MM/yyyy", BrazilianCulture), entry.Description,
                entry.DebitCode, accounts.GetValueOrDefault(entry.DebitCode),
                entry.CreditCode, accounts.GetValueOrDefault(entry.CreditCode),
                AccountingCsvWriter.Amount(entry.Amount), entry.ReversesId is null ? "Lançamento" : "Estorno",
                entry.Id.ToString(), entry.ReversesId?.ToString(), document?.DocumentTitle, document?.VersionId.ToString());
        }

        return csv.GetBytes();
    }
}
