using System.Globalization;
using System.Text;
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
        var text = new StringBuilder("\uFEFF");

        AppendRow(text, "Cliente", "Data", "Histórico", "Código do débito", "Conta de débito",
            "Código do crédito", "Conta de crédito", "Valor (R$)", "Tipo", "ID do lançamento", "ID do original",
            "Comprovante", "ID da versão do comprovante");

        foreach (var entry in entries)
        {
            var document = entry.EvidenceId is { } evidenceId ? evidence.GetValueOrDefault(evidenceId) : null;
            AppendRow(text, clientName, entry.EntryDate.ToString("dd/MM/yyyy", BrazilianCulture), entry.Description,
                entry.DebitCode, accounts.GetValueOrDefault(entry.DebitCode),
                entry.CreditCode, accounts.GetValueOrDefault(entry.CreditCode),
                entry.Amount.ToString("0.00", BrazilianCulture), entry.ReversesId is null ? "Lançamento" : "Estorno",
                entry.Id.ToString(), entry.ReversesId?.ToString(), document?.DocumentTitle, document?.VersionId.ToString());
        }

        return Encoding.UTF8.GetBytes(text.ToString());
    }

    private static void AppendRow(StringBuilder output, params string?[] columns)
    {
        for (var index = 0; index < columns.Length; index++)
        {
            if (index > 0)
                output.Append(';');

            var value = columns[index] ?? string.Empty;
            output.Append('"');
            if (LooksLikeFormula(value))
                output.Append('\'');
            output.Append(value.Replace("\"", "\"\""));
            output.Append('"');
        }

        output.Append("\r\n");
    }

    private static bool LooksLikeFormula(string text)
    {
        foreach (var character in text)
        {
            // Spreadsheet importers may trim whitespace or ignore invisible formatting characters.
            if (character is '\t' or '\r' or '\n')
                return true;
            if (char.IsWhiteSpace(character) || char.IsControl(character)
                || char.GetUnicodeCategory(character) == UnicodeCategory.Format)
                continue;

            return character is '=' or '+' or '-' or '@' or '＝' or '＋' or '－' or '＠';
        }

        return false;
    }
}
