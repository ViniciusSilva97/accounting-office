using System.Globalization;
using System.Text;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.Routines;

public static class FiscalFileReconciliation
{
    public const int MaxFileBytes = 256 * 1024;
    private const int MaxRows = 2000;
    private const string Header = "competencia;cnpj;chave;valor";
    private static readonly CultureInfo BrazilianCulture = CultureInfo.GetCultureInfo("pt-BR");

    public static async Task<FiscalReconciliationResult> CompareAsync(
        Stream officeFile, Stream erpFile, DateOnly period, CancellationToken ct)
    {
        var office = await ReadAsync(officeFile, period, "Escritório", ct);
        var erp = await ReadAsync(erpFile, period, "ERP", ct);
        var differences = new List<FiscalReconciliationDifference>();
        var matched = 0;
        foreach (var key in office.Keys.Union(erp.Keys).OrderBy(key => key.Cnpj, StringComparer.Ordinal)
                     .ThenBy(key => key.AccessKey, StringComparer.Ordinal))
        {
            var inOffice = office.TryGetValue(key, out var officeAmount);
            var inErp = erp.TryGetValue(key, out var erpAmount);
            if (inOffice && inErp && officeAmount == erpAmount)
            {
                matched++;
                continue;
            }

            differences.Add(new FiscalReconciliationDifference(key.Cnpj, key.AccessKey,
                inOffice ? officeAmount : null, inErp ? erpAmount : null));
        }

        return new FiscalReconciliationResult(office.Count, erp.Count, matched, differences.AsReadOnly());
    }

    private static async Task<Dictionary<(string Cnpj, string AccessKey), decimal>> ReadAsync(
        Stream input, DateOnly period, string source, CancellationToken ct)
    {
        using var reader = new StreamReader(input, new UTF8Encoding(false, true),
            detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true);
        var rows = new Dictionary<(string Cnpj, string AccessKey), decimal>();
        var expected = period.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        try
        {
            var header = await reader.ReadLineAsync(ct);
            if (!string.Equals(header?.TrimStart('\uFEFF').Trim(), Header, StringComparison.OrdinalIgnoreCase))
                throw new DomainValidationException($"{source}: use o cabeçalho {Header}.");

            var lineNumber = 1;
            while (await reader.ReadLineAsync(ct) is { } line)
            {
                lineNumber++;
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                if (rows.Count >= MaxRows)
                    throw new DomainValidationException($"{source}: o arquivo excede {MaxRows} registros.");

                var fields = line.Split(';', StringSplitOptions.TrimEntries);
                if (fields.Length != 4 || fields[0] != expected)
                    throw new DomainValidationException($"{source}: confira o formato e a competência na linha {lineNumber}.");
                if (!IsIdentifier(fields[1], 14) || !IsIdentifier(fields[2], 44))
                    throw new DomainValidationException($"{source}: informe CNPJ e chave de acesso sem pontuação na linha {lineNumber}.");
                if (!TryReadAmount(fields[3], out var amount))
                    throw new DomainValidationException($"{source}: informe um valor com vírgula decimal, sem separador de milhar, na linha {lineNumber}.");
                if (!rows.TryAdd((fields[1].ToUpperInvariant(), fields[2].ToUpperInvariant()), amount))
                    throw new DomainValidationException($"{source}: estabelecimento e chave duplicados na linha {lineNumber}.");
            }
        }
        catch (DecoderFallbackException)
        {
            throw new DomainValidationException($"{source}: salve o CSV em UTF-8.");
        }

        return rows;
    }

    private static bool IsIdentifier(string value, int length) =>
        value.Length == length && value.All(char.IsAsciiLetterOrDigit);

    private static bool TryReadAmount(string value, out decimal amount)
    {
        amount = 0;
        var parts = value.Split(',');
        return parts.Length is 1 or 2 && parts[0].Length is > 0 and <= 13 && parts[0].All(char.IsAsciiDigit)
            && (parts.Length == 1 || (parts[1].Length is 1 or 2 && parts[1].All(char.IsAsciiDigit)))
            && decimal.TryParse(value, NumberStyles.AllowDecimalPoint, BrazilianCulture, out amount);
    }
}

public sealed record FiscalReconciliationResult(
    int OfficeCount, int ErpCount, int MatchCount, IReadOnlyList<FiscalReconciliationDifference> Differences);

public sealed record FiscalReconciliationDifference(
    string Cnpj, string AccessKey, decimal? OfficeAmount, decimal? ErpAmount);
