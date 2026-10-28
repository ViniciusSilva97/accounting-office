using System.Globalization;
using System.Text;

namespace AccountingOffice.Application.BusinessFiles;

internal sealed record Afd004Header(
    string LayoutVersion,
    string EmployerName,
    string EmployerTaxId,
    string DeviceOrRegistration,
    string DeveloperTaxId,
    string Model,
    DateOnly? InitialDate,
    DateOnly? FinalDate,
    DateTimeOffset? GeneratedAt,
    bool CrcValid);

internal sealed record Afd004Record(
    int LineNumber,
    long Nsr,
    char Type,
    DateTimeOffset? OccurredAt,
    string? EmployeeCpf,
    string? EmployeeName,
    string? Detail,
    bool? IsOffline,
    bool? CrcValid);

internal sealed record Afd004Trailer(IReadOnlyDictionary<char, int> Counts);

internal sealed record Afd004Document(
    Afd004Header Header,
    IReadOnlyList<Afd004Record> Records,
    Afd004Trailer? Trailer,
    bool SignaturePresent,
    bool DetachedSignatureDeclared,
    bool UsesCrLf,
    int BlankLineCount,
    int UnknownRecordCount,
    int InvalidLengthCount,
    int InvalidHashCount);

internal static class Afd004Reader
{
    private const int MaximumBytes = 5_000_000;
    private const int MaximumLines = 200_000;
    private const int MaximumLineLength = 4_096;
    private const string DetachedSignatureMarker = "ASSINATURA_DIGITAL_EM_ARQUIVO_P7S";

    public static bool LooksLikeAfd(ReadOnlySpan<byte> prefix)
    {
        var text = Encoding.Latin1.GetString(prefix);
        var lineEnd = text.IndexOfAny(['\r', '\n']);
        var firstLine = lineEnd >= 0 ? text[..lineEnd] : text;
        return firstLine.Length >= 200
            && firstLine.StartsWith("0000000001", StringComparison.Ordinal);
    }

    public static string DetectLayoutVersion(ReadOnlySpan<byte> prefix)
    {
        var text = Encoding.Latin1.GetString(prefix);
        var lineEnd = text.IndexOfAny(['\r', '\n']);
        var firstLine = lineEnd >= 0 ? text[..lineEnd] : text;
        if (firstLine.Length >= 253 && IsDigits(firstLine.AsSpan(250, 3)))
        {
            return firstLine.Substring(250, 3);
        }

        if (firstLine.Length >= 237 && IsDigits(firstLine.AsSpan(234, 3)))
        {
            return firstLine.Substring(234, 3);
        }

        return "não identificada";
    }

    public static async Task<Afd004Document> ReadAsync(
        Stream content,
        CancellationToken cancellationToken)
    {
        if (content.CanSeek)
        {
            content.Position = 0;
        }

        await using var buffer = new MemoryStream();
        var chunk = new byte[64 * 1024];
        while (true)
        {
            var read = await content.ReadAsync(chunk.AsMemory(), cancellationToken);
            if (read == 0)
            {
                break;
            }

            if (buffer.Length + read > MaximumBytes)
            {
                throw new InvalidDataException("O AFD excede o limite seguro de leitura desta versão.");
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }

        var text = Encoding.Latin1.GetString(buffer.GetBuffer(), 0, checked((int)buffer.Length));
        if (text.IndexOf('\0') >= 0)
        {
            throw new InvalidDataException("O AFD contém bytes nulos inesperados.");
        }

        var usesCrLf = UsesOnlyCrLf(text);
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var lines = normalized.Split('\n');
        if (lines.Length > 0 && lines[^1].Length == 0)
        {
            lines = lines[..^1];
        }

        if (lines.Length == 0 || lines.Length > MaximumLines)
        {
            throw new InvalidDataException("A quantidade de linhas do AFD está fora do limite seguro.");
        }

        if (lines.Any(line => line.Length > MaximumLineLength))
        {
            throw new InvalidDataException("O AFD contém uma linha maior que o limite seguro.");
        }

        var headerLine = lines[0];
        if (headerLine.Length != 302
            || !headerLine.StartsWith("0000000001", StringComparison.Ordinal)
            || Slice(headerLine, 250, 3) != "004")
        {
            throw new InvalidDataException("O cabeçalho não corresponde ao leiaute AFD 004.");
        }

        var header = new Afd004Header(
            Slice(headerLine, 250, 3),
            Slice(headerLine, 39, 150).Trim(),
            Slice(headerLine, 11, 14).Trim(),
            Slice(headerLine, 189, 17).Trim(),
            Slice(headerLine, 254, 14).Trim(),
            Slice(headerLine, 268, 30).Trim(),
            ParseDate(Slice(headerLine, 206, 10)),
            ParseDate(Slice(headerLine, 216, 10)),
            ParseDateTime(Slice(headerLine, 226, 24)),
            ValidateCrc(headerLine));

        var records = new List<Afd004Record>();
        Afd004Trailer? trailer = null;
        var signaturePresent = false;
        var detachedSignatureDeclared = false;
        var blankLines = 0;
        var unknownRecords = 0;
        var invalidLengths = 0;
        var invalidHashes = 0;

        for (var index = 1; index < lines.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = lines[index];
            var lineNumber = index + 1;
            if (line.Length == 0)
            {
                blankLines++;
                continue;
            }

            if (trailer is not null)
            {
                signaturePresent = true;
                detachedSignatureDeclared |= string.Equals(
                    line.TrimEnd(),
                    DetachedSignatureMarker,
                    StringComparison.Ordinal);
                if (line.Length != 100)
                {
                    invalidLengths++;
                }

                continue;
            }

            if (IsTrailer(line))
            {
                trailer = ParseTrailer(line);
                continue;
            }

            if (line.Length < 10 || !long.TryParse(
                    line.AsSpan(0, 9),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var nsr))
            {
                unknownRecords++;
                continue;
            }

            var type = line[9];
            var expectedLength = ExpectedLength(type);
            if (expectedLength is null)
            {
                unknownRecords++;
                continue;
            }

            if (line.Length != expectedLength.Value)
            {
                invalidLengths++;
                continue;
            }

            var record = ParseRecord(line, lineNumber, nsr, type);
            if (type == '7' && !IsHex(Slice(line, 73, 64)))
            {
                invalidHashes++;
            }

            records.Add(record);
        }

        return new Afd004Document(
            header,
            records,
            trailer,
            signaturePresent,
            detachedSignatureDeclared,
            usesCrLf,
            blankLines,
            unknownRecords,
            invalidLengths,
            invalidHashes);
    }

    public static string MaskIdentifier(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "Não informado";
        }

        var normalized = value.Trim();
        return normalized.Length <= 4
            ? new string('*', normalized.Length)
            : $"{new string('*', normalized.Length - 4)}{normalized[^4..]}";
    }

    public static string FormatDate(DateOnly? value) =>
        value?.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("pt-BR")) ?? "Não informado";

    public static string FormatDateTime(DateTimeOffset? value) =>
        value?.ToString("dd/MM/yyyy 'às' HH:mm (zzz)", CultureInfo.GetCultureInfo("pt-BR"))
        ?? "Não informado";

    public static bool HasStrictNsrOrder(Afd004Document document)
    {
        long? previous = null;
        foreach (var record in document.Records)
        {
            if (previous is not null && record.Nsr <= previous)
            {
                return false;
            }

            previous = record.Nsr;
        }

        return true;
    }

    public static bool TrailerMatches(Afd004Document document)
    {
        if (document.Trailer is null)
        {
            return false;
        }

        return Enumerable.Range(2, 6)
            .Select(value => (char)('0' + value))
            .All(type => document.Trailer.Counts.GetValueOrDefault(type)
                == document.Records.Count(record => record.Type == type));
    }

    private static Afd004Record ParseRecord(
        string line,
        int lineNumber,
        long nsr,
        char type) => type switch
        {
            '2' => new(lineNumber, nsr, type, ParseDateTime(Slice(line, 10, 24)), null, null,
                $"Alteração do empregador por {MaskIdentifier(Slice(line, 34, 14))}", null, ValidateCrc(line)),
            '3' => new(lineNumber, nsr, type, ParseDateTime(Slice(line, 10, 24)),
                Slice(line, 34, 12).Trim(), null, "REP-C/REP-A", null, ValidateCrc(line)),
            '4' => new(lineNumber, nsr, type, ParseDateTime(Slice(line, 10, 24)), null, null,
                $"Relógio ajustado para {FormatDateTime(ParseDateTime(Slice(line, 34, 24)))}", null, ValidateCrc(line)),
            '5' => new(lineNumber, nsr, type, ParseDateTime(Slice(line, 10, 24)),
                Slice(line, 35, 12).Trim(), Slice(line, 47, 52).Trim(),
                EmployeeOperationLabel(line[34]), null, ValidateCrc(line)),
            '6' => new(lineNumber, nsr, type, ParseDateTime(Slice(line, 10, 24)), null, null,
                SensitiveEventLabel(Slice(line, 34, 2)), null, null),
            '7' => new(lineNumber, nsr, type, ParseDateTime(Slice(line, 10, 24)),
                Slice(line, 34, 12).Trim(), null, CollectorLabel(Slice(line, 70, 2)),
                line[72] == '1', null),
            _ => throw new InvalidDataException("Tipo de registro AFD inesperado."),
        };

    private static Afd004Trailer ParseTrailer(string line)
    {
        var counts = new Dictionary<char, int>();
        for (var type = 2; type <= 7; type++)
        {
            var start = 9 + ((type - 2) * 9);
            counts[(char)('0' + type)] = int.TryParse(
                line.AsSpan(start, 9),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var count)
                ? count
                : -1;
        }

        return new Afd004Trailer(counts);
    }

    private static bool IsTrailer(string line) =>
        line.Length == 64
        && line.StartsWith("999999999", StringComparison.Ordinal)
        && line[63] == '9';

    private static int? ExpectedLength(char type) => type switch
    {
        '2' => 331,
        '3' => 50,
        '4' => 73,
        '5' => 118,
        '6' => 36,
        '7' => 137,
        _ => null,
    };

    private static bool ValidateCrc(string line)
    {
        if (line.Length < 5)
        {
            return false;
        }

        var expected = line[^4..];
        if (!IsHex(expected))
        {
            return false;
        }

        ushort crc = 0;
        foreach (var value in Encoding.Latin1.GetBytes(line[..^4]))
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0
                    ? (ushort)((crc >> 1) ^ 0x8408)
                    : (ushort)(crc >> 1);
            }
        }

        return string.Equals(
            crc.ToString("X4", CultureInfo.InvariantCulture),
            expected,
            StringComparison.OrdinalIgnoreCase);
    }

    private static DateOnly? ParseDate(string value) =>
        DateOnly.TryParseExact(
            value.Trim(),
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsed)
            ? parsed
            : null;

    private static DateTimeOffset? ParseDateTime(string value)
    {
        var normalized = value.Trim();
        if (normalized.Length == 24
            && (normalized[^5] == '+' || normalized[^5] == '-'))
        {
            normalized = $"{normalized[..^2]}:{normalized[^2..]}";
        }

        return DateTimeOffset.TryParseExact(
            normalized,
            "yyyy-MM-dd'T'HH:mm:sszzz",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsed)
            ? parsed
            : null;
    }

    private static bool UsesOnlyCrLf(string text)
    {
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] == '\n' && (index == 0 || text[index - 1] != '\r'))
            {
                return false;
            }

            if (text[index] == '\r' && (index + 1 >= text.Length || text[index + 1] != '\n'))
            {
                return false;
            }
        }

        return true;
    }

    private static string Slice(string value, int start, int length) =>
        start >= 0 && length >= 0 && start + length <= value.Length
            ? value.Substring(start, length)
            : string.Empty;

    private static bool IsDigits(ReadOnlySpan<char> value)
    {
        foreach (var character in value)
        {
            if (!char.IsAsciiDigit(character))
            {
                return false;
            }
        }

        return value.Length > 0;
    }

    private static bool IsHex(string value) =>
        value.Length > 0 && value.All(Uri.IsHexDigit);

    private static string EmployeeOperationLabel(char value) => value switch
    {
        'I' => "Inclusão de empregado",
        'A' => "Alteração de empregado",
        'E' => "Exclusão de empregado",
        _ => "Operação de empregado não reconhecida",
    };

    private static string CollectorLabel(string value) => value switch
    {
        "01" => "Aplicativo móvel",
        "02" => "Navegador",
        "03" => "Aplicativo desktop",
        "04" => "Dispositivo eletrônico",
        "05" => "Outro dispositivo eletrônico",
        _ => "Coletor não reconhecido",
    };

    private static string SensitiveEventLabel(string value) => value switch
    {
        "01" => "Abertura do REP por manutenção ou violação",
        "02" => "Retorno de energia",
        "03" => "Introdução de memória externa na porta fiscal",
        "04" => "Retirada de memória externa da porta fiscal",
        "05" => "Emissão da relação instantânea de marcações",
        "06" => "Erro de impressão",
        "07" => "Disponibilidade de serviço",
        "08" => "Indisponibilidade de serviço",
        _ => "Evento sensível não reconhecido",
    };
}
