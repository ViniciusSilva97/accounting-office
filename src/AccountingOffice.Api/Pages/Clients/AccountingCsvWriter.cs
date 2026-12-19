using System.Globalization;
using System.Text;

namespace AccountingOffice.Api.Pages.Clients;

internal sealed class AccountingCsvWriter
{
    private static readonly CultureInfo BrazilianCulture = CultureInfo.GetCultureInfo("pt-BR");
    private readonly StringBuilder output = new("\uFEFF");

    public static string Amount(decimal value) => value.ToString("0.00", BrazilianCulture);

    public byte[] GetBytes() => Encoding.UTF8.GetBytes(output.ToString());

    public void AppendRow(params string?[] columns)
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
