using System.Globalization;
using System.Net;
using System.Text;
using System.Xml;

namespace AccountingOffice.Application.BusinessFiles;

internal sealed record OfxHeader(
    string Version,
    string Syntax,
    string Encoding);

internal sealed record OfxAccount(
    string Kind,
    string BankId,
    string BranchId,
    string AccountId,
    string AccountType);

internal sealed record OfxTransaction(
    string Type,
    DateTime? PostedAt,
    decimal? Amount,
    string FitId,
    string CheckNumber,
    string Name,
    string Memo);

internal sealed record OfxDocument(
    OfxHeader Header,
    OfxAccount Account,
    string Currency,
    DateTime? InitialDate,
    DateTime? FinalDate,
    decimal? LedgerBalance,
    DateTime? LedgerBalanceAt,
    decimal? AvailableBalance,
    IReadOnlyList<OfxTransaction> Transactions,
    int StatementCount,
    int InvalidTransactionCount,
    IReadOnlyList<string> StructuralProblems);

internal static class OfxReader
{
    private const int MaximumBytes = 10_000_000;
    private const int MaximumTransactions = 100_000;
    private const int MaximumProblemCount = 100;

    public static bool LooksLikeOfx(ReadOnlySpan<byte> prefix)
    {
        var text = Encoding.Latin1.GetString(prefix);
        return text.Contains("<OFX", StringComparison.OrdinalIgnoreCase)
            && (text.Contains("OFXHEADER", StringComparison.OrdinalIgnoreCase)
                || text.TrimStart('\uFEFF', ' ', '\t', '\r', '\n')
                    .StartsWith("<?xml", StringComparison.OrdinalIgnoreCase));
    }

    public static string DetectVersion(ReadOnlySpan<byte> prefix)
    {
        var text = Encoding.Latin1.GetString(prefix);
        var version = HeaderValue(text, "VERSION");
        if (version.Length == 0)
        {
            version = ProcessingInstructionValue(text, "VERSION");
        }

        return version.Length == 0 ? "não identificada" : Limit(version, 32);
    }

    public static string DetectSyntax(ReadOnlySpan<byte> prefix)
    {
        var text = Encoding.Latin1.GetString(prefix);
        var header = HeaderValue(text, "OFXHEADER");
        if (header.Length == 0)
        {
            header = ProcessingInstructionValue(text, "OFXHEADER");
        }

        return header.StartsWith('2')
            || text.TrimStart('\uFEFF', ' ', '\t', '\r', '\n')
                .StartsWith("<?xml", StringComparison.OrdinalIgnoreCase)
            ? "XML"
            : "SGML";
    }

    public static async Task<OfxDocument> ReadAsync(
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
                throw new InvalidDataException("O OFX excede o limite seguro de leitura desta versão.");
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }

        var bytes = buffer.ToArray();
        var text = Decode(bytes);
        if (text.IndexOf('\0') >= 0)
        {
            throw new InvalidDataException("O OFX contém bytes nulos inesperados.");
        }

        if (text.Contains("<!DOCTYPE", StringComparison.OrdinalIgnoreCase)
            || text.Contains("<!ENTITY", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("DTD e entidades não são permitidos em arquivos OFX.");
        }

        var prefixLength = Math.Min(bytes.Length, 128 * 1024);
        var prefix = bytes.AsSpan(0, prefixLength);
        if (!LooksLikeOfx(prefix))
        {
            throw new InvalidDataException("O conteúdo não corresponde a um arquivo OFX reconhecível.");
        }

        var syntax = DetectSyntax(prefix);
        if (syntax == "XML")
        {
            ValidateXml(text);
        }

        var problems = new List<string>();
        var version = DetectVersion(prefix);
        var encoding = HeaderValue(text, "ENCODING");
        if (encoding.Length == 0)
        {
            encoding = XmlEncoding(text);
        }

        var bankStatements = ExtractBlocks(text, "STMTRS", problems);
        var cardStatements = ExtractBlocks(text, "CCSTMTRS", problems);
        var statementCount = bankStatements.Count + cardStatements.Count;
        if (statementCount == 0)
        {
            throw new InvalidDataException("O OFX não contém extrato bancário ou de cartão suportado.");
        }

        if (statementCount > 1)
        {
            AddProblem(problems, "O arquivo possui múltiplos extratos; esta versão apresenta somente o primeiro.");
        }

        var isCard = bankStatements.Count == 0;
        var statement = isCard ? cardStatements[0] : bankStatements[0];
        var accountTag = isCard ? "CCACCTFROM" : "BANKACCTFROM";
        var accountBlock = ExtractFirstBlock(statement, accountTag, problems) ?? string.Empty;
        var account = new OfxAccount(
            isCard ? "Cartão de crédito" : "Conta bancária",
            Value(accountBlock, "BANKID"),
            Value(accountBlock, "BRANCHID"),
            Value(accountBlock, "ACCTID"),
            Value(accountBlock, "ACCTTYPE"));
        if (account.AccountId.Length == 0)
        {
            AddProblem(problems, "Identificador da conta não foi localizado.");
        }

        var transactionList = ExtractFirstBlock(statement, "BANKTRANLIST", problems) ?? statement;
        var transactionBlocks = ExtractBlocks(transactionList, "STMTTRN", problems);
        if (transactionBlocks.Count > MaximumTransactions)
        {
            throw new InvalidDataException("O OFX excede o limite seguro de transações desta versão.");
        }

        var transactions = new List<OfxTransaction>(transactionBlocks.Count);
        var invalidTransactions = 0;
        foreach (var block in transactionBlocks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var postedAt = ParseDate(Value(block, "DTPOSTED"));
            var amount = ParseAmount(Value(block, "TRNAMT"));
            var fitId = Value(block, "FITID");
            var type = Value(block, "TRNTYPE");
            if (postedAt is null || amount is null || fitId.Length == 0 || type.Length == 0)
            {
                invalidTransactions++;
            }

            transactions.Add(new OfxTransaction(
                type,
                postedAt,
                amount,
                fitId,
                Value(block, "CHECKNUM"),
                Value(block, "NAME"),
                Value(block, "MEMO")));
        }

        var ledgerBlock = ExtractFirstBlock(statement, "LEDGERBAL", problems);
        var availableBlock = ExtractFirstBlock(statement, "AVAILCASH", problems)
            ?? ExtractFirstBlock(statement, "AVAILBAL", problems);
        var currency = Limit(Value(statement, "CURDEF"), 8);
        if (currency.Length == 0)
        {
            AddProblem(problems, "Moeda do extrato não foi informada.");
        }

        var initialDate = ParseDate(Value(transactionList, "DTSTART"));
        var finalDate = ParseDate(Value(transactionList, "DTEND"));
        if (initialDate is null || finalDate is null)
        {
            AddProblem(problems, "Período do extrato não foi informado ou possui data inválida.");
        }

        var ledgerBalance = ParseAmount(Value(ledgerBlock ?? string.Empty, "BALAMT"));
        if (ledgerBalance is null)
        {
            AddProblem(problems, "Saldo contábil declarado não foi localizado ou possui valor inválido.");
        }

        return new OfxDocument(
            new OfxHeader(version, syntax, encoding.Length == 0 ? "Não informado" : Limit(encoding, 32)),
            account,
            currency,
            initialDate,
            finalDate,
            ledgerBalance,
            ParseDate(Value(ledgerBlock ?? string.Empty, "DTASOF")),
            ParseAmount(Value(availableBlock ?? string.Empty, "BALAMT")),
            transactions,
            statementCount,
            invalidTransactions,
            problems);
    }

    public static int DuplicateFitIdCount(OfxDocument document) =>
        document.Transactions
            .Where(transaction => transaction.FitId.Length > 0)
            .GroupBy(transaction => transaction.FitId, StringComparer.Ordinal)
            .Sum(group => Math.Max(0, group.Count() - 1));

    public static string MaskIdentifier(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "Não informado";
        }

        var normalized = value.Trim();
        if (normalized.Length <= 4)
        {
            return new string('*', normalized.Length);
        }

        var maskedLength = Math.Min(28, normalized.Length - 4);
        return $"{new string('*', maskedLength)}{normalized[^4..]}";
    }

    public static string FormatDate(DateTime? value) =>
        value?.ToString("dd/MM/yyyy HH:mm", CultureInfo.GetCultureInfo("pt-BR")) ?? "Não informado";

    public static string FormatMoney(decimal? value, string currency) =>
        value is null
            ? "Não informado"
            : $"{(currency.Length == 0 ? "" : $"{currency} ")}{value.Value.ToString("N2", CultureInfo.GetCultureInfo("pt-BR"))}";

    private static string Decode(byte[] bytes)
    {
        var asciiPrefix = Encoding.Latin1.GetString(bytes, 0, Math.Min(bytes.Length, 4_096));
        var utf8Declared = asciiPrefix.Contains("ENCODING:UTF-8", StringComparison.OrdinalIgnoreCase)
            || asciiPrefix.Contains("encoding=\"UTF-8\"", StringComparison.OrdinalIgnoreCase)
            || asciiPrefix.Contains("encoding='UTF-8'", StringComparison.OrdinalIgnoreCase);
        var hasUtf8Bom = bytes.Length >= 3
            && bytes[0] == 0xEF
            && bytes[1] == 0xBB
            && bytes[2] == 0xBF;
        if (utf8Declared || hasUtf8Bom)
        {
            try
            {
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException exception)
            {
                throw new InvalidDataException("O OFX declara UTF-8, mas contém bytes inválidos.", exception);
            }
        }

        return Encoding.Latin1.GetString(bytes);
    }

    private static void ValidateXml(string text)
    {
        var start = text.IndexOf('<');
        if (start < 0)
        {
            throw new InvalidDataException("O corpo XML do OFX não foi localizado.");
        }

        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaximumBytes,
            IgnoreComments = true,
            IgnoreProcessingInstructions = false,
        };
        try
        {
            using var reader = XmlReader.Create(new StringReader(text[start..]), settings);
            while (reader.Read())
            {
            }
        }
        catch (XmlException exception)
        {
            throw new InvalidDataException("O OFX XML não está bem-formado.", exception);
        }
    }

    private static IReadOnlyList<string> ExtractBlocks(
        string scope,
        string tag,
        ICollection<string> problems)
    {
        var blocks = new List<string>();
        var position = 0;
        while (position < scope.Length)
        {
            var opening = FindOpeningTag(scope, tag, position);
            if (opening < 0)
            {
                break;
            }

            var openingEnd = scope.IndexOf('>', opening);
            if (openingEnd < 0)
            {
                AddProblem(problems, $"Abertura do bloco {tag} está incompleta.");
                break;
            }

            var closing = scope.IndexOf($"</{tag}>", openingEnd + 1, StringComparison.OrdinalIgnoreCase);
            if (closing < 0)
            {
                AddProblem(problems, $"Fechamento do bloco {tag} não foi localizado.");
                break;
            }

            blocks.Add(scope[(openingEnd + 1)..closing]);
            position = closing + tag.Length + 3;
            if (blocks.Count > MaximumTransactions)
            {
                break;
            }
        }

        return blocks;
    }

    private static string? ExtractFirstBlock(
        string scope,
        string tag,
        ICollection<string> problems) =>
        ExtractBlocks(scope, tag, problems).FirstOrDefault();

    private static string Value(string scope, string tag)
    {
        var opening = FindOpeningTag(scope, tag, 0);
        if (opening < 0)
        {
            return string.Empty;
        }

        var openingEnd = scope.IndexOf('>', opening);
        if (openingEnd < 0)
        {
            return string.Empty;
        }

        var valueStart = openingEnd + 1;
        while (valueStart < scope.Length && char.IsWhiteSpace(scope[valueStart]))
        {
            valueStart++;
        }
        var nextTag = scope.IndexOf('<', valueStart);
        var lineFeed = scope.IndexOfAny(['\r', '\n'], valueStart);
        var valueEnd = new[] { nextTag, lineFeed }
            .Where(index => index >= 0)
            .DefaultIfEmpty(scope.Length)
            .Min();
        return Limit(WebUtility.HtmlDecode(scope[valueStart..valueEnd].Trim()), 2_000);
    }

    private static int FindOpeningTag(string scope, string tag, int start)
    {
        var needle = $"<{tag}";
        var position = start;
        while (position < scope.Length)
        {
            var found = scope.IndexOf(needle, position, StringComparison.OrdinalIgnoreCase);
            if (found < 0)
            {
                return -1;
            }

            var boundary = found + needle.Length;
            if (boundary < scope.Length && (scope[boundary] == '>' || char.IsWhiteSpace(scope[boundary])))
            {
                return found;
            }

            position = boundary;
        }

        return -1;
    }

    private static DateTime? ParseDate(string value)
    {
        if (value.Length < 8 || !value[..8].All(char.IsAsciiDigit))
        {
            return null;
        }

        var length = value.Length >= 14 && value[..14].All(char.IsAsciiDigit) ? 14 : 8;
        return DateTime.TryParseExact(
            value[..length],
            length == 14 ? "yyyyMMddHHmmss" : "yyyyMMdd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsed)
            ? parsed
            : null;
    }

    private static decimal? ParseAmount(string value) =>
        decimal.TryParse(
            value,
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out var parsed)
            ? parsed
            : null;

    private static string HeaderValue(string text, string key)
    {
        var bodyStart = text.IndexOf("<OFX", StringComparison.OrdinalIgnoreCase);
        var header = bodyStart >= 0 ? text[..bodyStart] : text;
        foreach (var line in header.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var separator = line.IndexOf(':');
            if (separator > 0
                && string.Equals(line[..separator].Trim(), key, StringComparison.OrdinalIgnoreCase))
            {
                return line[(separator + 1)..].Trim();
            }
        }

        return string.Empty;
    }

    private static string ProcessingInstructionValue(string text, string key)
    {
        var instructionStart = text.IndexOf("<?OFX", StringComparison.OrdinalIgnoreCase);
        if (instructionStart < 0)
        {
            return string.Empty;
        }

        var instructionEnd = text.IndexOf("?>", instructionStart, StringComparison.Ordinal);
        var prefix = instructionEnd > instructionStart
            ? text[instructionStart..instructionEnd]
            : text[instructionStart..Math.Min(text.Length, instructionStart + 2_048)];
        foreach (var quote in new[] { '"', '\'' })
        {
            var needle = $"{key}={quote}";
            var start = prefix.IndexOf(needle, StringComparison.OrdinalIgnoreCase);
            if (start >= 0)
            {
                start += needle.Length;
                var end = prefix.IndexOf(quote, start);
                if (end > start)
                {
                    return prefix[start..end].Trim();
                }
            }
        }

        return string.Empty;
    }

    private static string XmlEncoding(string text)
    {
        var declarationEnd = text.IndexOf("?>", StringComparison.Ordinal);
        if (declarationEnd < 0)
        {
            return string.Empty;
        }

        var declaration = text[..declarationEnd];
        foreach (var quote in new[] { '"', '\'' })
        {
            var needle = $"encoding={quote}";
            var start = declaration.IndexOf(needle, StringComparison.OrdinalIgnoreCase);
            if (start >= 0)
            {
                start += needle.Length;
                var end = declaration.IndexOf(quote, start);
                return end > start ? declaration[start..end] : string.Empty;
            }
        }

        return string.Empty;
    }

    private static void AddProblem(ICollection<string> problems, string message)
    {
        if (problems.Count < MaximumProblemCount && !problems.Contains(message, StringComparer.Ordinal))
        {
            problems.Add(message);
        }
    }

    private static string Limit(string value, int maximum) =>
        value.Length <= maximum ? value : value[..maximum];
}
