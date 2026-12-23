using System.Globalization;
using System.Text;

namespace AccountingOffice.Api.Pages.Clients;

internal sealed class AccountingCsvWriter
{
    private static readonly CultureInfo BrazilianCulture = CultureInfo.GetCultureInfo("pt-BR");
    private readonly StringBuilder output = new("\uFEFF");

    public static string Amount(decimal value) => value.ToString("0.00", BrazilianCulture);

    public byte[] GetBytes() => Encoding.UTF8.GetBytes(output.ToString());

    public void AppendRow(params string?[] columns) => AppendRowWithAmounts(columns);

    public void AppendRowWithAmounts(IReadOnlyList<string?> textColumns, params decimal?[] amounts)
    {
        for (var index = 0; index < textColumns.Count; index++)
            AppendCell(textColumns[index] ?? string.Empty, index > 0, escapeFormula: true);

        for (var index = 0; index < amounts.Length; index++)
        {
            var text = amounts[index] is { } amount ? Amount(amount) : string.Empty;
            AppendCell(text, textColumns.Count + index > 0, escapeFormula: false);
        }

        output.Append("\r\n");
    }

    private void AppendCell(string value, bool hasSeparator, bool escapeFormula)
    {
        if (hasSeparator)
            output.Append(';');
        output.Append('"');
        if (escapeFormula && LooksLikeFormula(value))
            output.Append('\'');
        output.Append(value.Replace("\"", "\"\""));
        output.Append('"');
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
