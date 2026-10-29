using System.Globalization;
using System.Text;

namespace AccountingOffice.Application.BusinessFiles;

internal sealed record Cnab240Header(
    string BankCode,
    string CompanyRegistration,
    string Agreement,
    string Agency,
    string Account,
    string CompanyName,
    string BankName,
    string DirectionCode,
    DateOnly? CreatedOn,
    TimeOnly? CreatedAt,
    string Sequence,
    string LayoutVersion);

internal sealed record Cnab240Batch(
    string Number,
    string OperationCode,
    string ServiceCode,
    string LayoutVersion,
    int DetailCount,
    int DeclaredRecordCount,
    int ActualRecordCount);

internal sealed record Cnab240Detail(
    int LineNumber,
    string BatchNumber,
    string Sequence,
    string Segment,
    string MovementCode);

internal sealed record Cnab240Document(
    Cnab240Header Header,
    IReadOnlyList<Cnab240Batch> Batches,
    IReadOnlyList<Cnab240Detail> Details,
    int DeclaredBatchCount,
    int DeclaredRecordCount,
    int ActualRecordCount,
    bool UsesCrLf,
    IReadOnlyList<string> StructuralProblems);

internal static class Cnab240Reader
{
    private const int RecordLength = 240;
    private const int MaximumBytes = 10_000_000;
    private const int MaximumRecords = 250_000;
    private const int MaximumProblems = 100;

    public static bool LooksLikeCnab240(ReadOnlySpan<byte> prefix)
    {
        if (prefix.IsEmpty || prefix.IndexOf((byte)0) >= 0)
        {
            return false;
        }

        var text = Encoding.Latin1.GetString(prefix);
        var firstBreak = text.AsSpan().IndexOfAny('\r', '\n');
        var firstLine = firstBreak >= 0 ? text[..firstBreak] : text;
        return firstLine.Length == RecordLength
            && IsDigits(firstLine.AsSpan(0, 3))
            && firstLine.AsSpan(3, 4).SequenceEqual("0000")
            && firstLine[7] == '0';
    }

    public static string DetectLayoutVersion(ReadOnlySpan<byte> prefix)
    {
        if (!LooksLikeCnab240(prefix))
        {
            return "não identificado";
        }

        var text = Encoding.Latin1.GetString(prefix);
        var firstBreak = text.AsSpan().IndexOfAny('\r', '\n');
        var firstLine = firstBreak >= 0 ? text[..firstBreak] : text;
        var version = Field(firstLine, 164, 166);
        return version.Length == 0 ? "não informado" : version;
    }

    public static async Task<Cnab240Document> ReadAsync(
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
                throw new InvalidDataException("O CNAB excede o limite seguro de leitura desta versão.");
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }

        var bytes = buffer.ToArray();
        if (bytes.Length == 0)
        {
            throw new InvalidDataException("O arquivo CNAB está vazio.");
        }

        var text = Encoding.Latin1.GetString(bytes);
        if (text.IndexOf('\0') >= 0 || text.IndexOf('\t') >= 0)
        {
            throw new InvalidDataException("O CNAB contém caracteres de controle inesperados.");
        }

        var usesCrLf = text.Contains("\r\n", StringComparison.Ordinal);
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n');
        var lines = normalized.Split('\n').ToList();
        if (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        if (lines.Count == 0 || lines.Count > MaximumRecords)
        {
            throw new InvalidDataException("O CNAB não possui uma quantidade segura de registros.");
        }

        if (lines.Any(line => line.Length != RecordLength))
        {
            throw new InvalidDataException("Todos os registros do CNAB 240 devem possuir exatamente 240 posições.");
        }

        if (!LooksLikeCnab240(Encoding.Latin1.GetBytes(lines[0])))
        {
            throw new InvalidDataException("O cabeçalho não corresponde ao CNAB 240 reconhecido.");
        }

        var problems = new List<string>();
        var headerLine = lines[0];
        var header = new Cnab240Header(
            Field(headerLine, 1, 3),
            Field(headerLine, 19, 32),
            Field(headerLine, 33, 52),
            JoinDv(Field(headerLine, 53, 57), Field(headerLine, 58, 58)),
            JoinDv(Field(headerLine, 59, 70), Field(headerLine, 71, 71)),
            LimitedField(headerLine, 73, 102),
            LimitedField(headerLine, 103, 132),
            Field(headerLine, 143, 143),
            ParseDate(Field(headerLine, 144, 151)),
            ParseTime(Field(headerLine, 152, 157)),
            Field(headerLine, 158, 163),
            Field(headerLine, 164, 166));

        if (header.DirectionCode is not ("1" or "2"))
        {
            AddProblem(problems, "Código de remessa/retorno do cabeçalho não reconhecido.");
        }

        if (header.CreatedOn is null || header.CreatedAt is null)
        {
            AddProblem(problems, "Data ou hora de geração do arquivo não foi informada corretamente.");
        }

        if (!IsDigits(header.LayoutVersion.AsSpan()) || header.LayoutVersion.Length != 3)
        {
            AddProblem(problems, "Versão do leiaute do arquivo não foi informada corretamente.");
        }

        var batchBuilders = new List<BatchBuilder>();
        var details = new List<Cnab240Detail>();
        BatchBuilder? currentBatch = null;
        for (var index = 1; index < lines.Count - 1; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = lines[index];
            var lineNumber = index + 1;
            var bankCode = Field(line, 1, 3);
            var batchNumber = Field(line, 4, 7);
            var recordType = line[7];
            if (!string.Equals(bankCode, header.BankCode, StringComparison.Ordinal))
            {
                AddProblem(problems, $"Registro {lineNumber} possui código de banco diferente do cabeçalho.");
            }

            switch (recordType)
            {
                case '1':
                    if (currentBatch is not null)
                    {
                        AddProblem(problems, $"Lote {currentBatch.Number} não foi encerrado antes do próximo cabeçalho.");
                    }

                    currentBatch = new BatchBuilder(
                        batchNumber,
                        Field(line, 9, 9),
                        Field(line, 10, 11),
                        Field(line, 14, 16),
                        lineNumber);
                    batchBuilders.Add(currentBatch);
                    break;
                case '2' or '4':
                    ValidateInsideBatch(currentBatch, batchNumber, lineNumber, recordType, problems);
                    break;
                case '3':
                    ValidateInsideBatch(currentBatch, batchNumber, lineNumber, recordType, problems);
                    var sequence = Field(line, 9, 13);
                    if (currentBatch is not null)
                    {
                        currentBatch.DetailCount++;
                        if (int.TryParse(sequence, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedSequence))
                        {
                            if (parsedSequence != currentBatch.DetailCount)
                            {
                                AddProblem(problems, $"Sequência do detalhe na linha {lineNumber} não é contínua dentro do lote.");
                            }
                        }
                        else
                        {
                            AddProblem(problems, $"Sequência do detalhe na linha {lineNumber} não é numérica.");
                        }
                    }

                    details.Add(new Cnab240Detail(
                        lineNumber,
                        batchNumber,
                        sequence,
                        Field(line, 14, 14),
                        Field(line, 16, 17)));
                    break;
                case '5':
                    ValidateInsideBatch(currentBatch, batchNumber, lineNumber, recordType, problems);
                    if (currentBatch is not null)
                    {
                        currentBatch.DeclaredRecordCount = ParseCount(Field(line, 18, 23));
                        currentBatch.ActualRecordCount = lineNumber - currentBatch.HeaderLineNumber + 1;
                        if (currentBatch.DeclaredRecordCount != currentBatch.ActualRecordCount)
                        {
                            AddProblem(problems, $"Quantidade declarada no trailer do lote {batchNumber} não confere com os registros encontrados.");
                        }
                    }

                    currentBatch = null;
                    break;
                default:
                    AddProblem(problems, $"Tipo de registro {recordType} não é válido na linha {lineNumber}.");
                    break;
            }
        }

        if (currentBatch is not null)
        {
            AddProblem(problems, $"Lote {currentBatch.Number} não possui trailer.");
        }

        var trailer = lines[^1];
        if (trailer[7] != '9' || Field(trailer, 4, 7) != "9999")
        {
            AddProblem(problems, "Trailer de arquivo CNAB 240 não foi localizado na última linha.");
        }

        if (Field(trailer, 1, 3) != header.BankCode)
        {
            AddProblem(problems, "Código de banco do trailer difere do cabeçalho.");
        }

        var declaredBatchCount = ParseCount(Field(trailer, 18, 23));
        var declaredRecordCount = ParseCount(Field(trailer, 24, 29));
        if (declaredBatchCount != batchBuilders.Count)
        {
            AddProblem(problems, "Quantidade de lotes declarada no trailer não confere com o arquivo.");
        }

        if (declaredRecordCount != lines.Count)
        {
            AddProblem(problems, "Quantidade de registros declarada no trailer não confere com o arquivo.");
        }

        return new Cnab240Document(
            header,
            batchBuilders.Select(builder => builder.Build()).ToArray(),
            details,
            declaredBatchCount,
            declaredRecordCount,
            lines.Count,
            usesCrLf,
            problems);
    }

    public static string Direction(string code) => code switch
    {
        "1" => "Remessa",
        "2" => "Retorno",
        _ => "Não identificada",
    };

    public static string Operation(string code) => code switch
    {
        "C" => "Crédito",
        "D" => "Débito",
        "E" => "Extrato",
        "I" => "Informações",
        _ => code.Length == 0 ? "Não informada" : $"Código {code}",
    };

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

        return $"{new string('*', Math.Min(12, normalized.Length - 4))}{normalized[^4..]}";
    }

    public static string FormatDate(DateOnly? value) =>
        value?.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("pt-BR")) ?? "Não informada";

    public static string FormatTime(TimeOnly? value) =>
        value?.ToString("HH:mm:ss", CultureInfo.InvariantCulture) ?? "Não informada";

    private static void ValidateInsideBatch(
        BatchBuilder? currentBatch,
        string batchNumber,
        int lineNumber,
        char recordType,
        ICollection<string> problems)
    {
        if (currentBatch is null)
        {
            AddProblem(problems, $"Registro tipo {recordType} na linha {lineNumber} está fora de um lote.");
        }
        else if (!string.Equals(currentBatch.Number, batchNumber, StringComparison.Ordinal))
        {
            AddProblem(problems, $"Registro na linha {lineNumber} referencia lote diferente do lote aberto.");
        }
    }

    private static string Field(string line, int firstPosition, int lastPosition) =>
        line[(firstPosition - 1)..lastPosition].Trim();

    private static string LimitedField(string line, int firstPosition, int lastPosition)
    {
        var value = Field(line, firstPosition, lastPosition);
        return value.Length <= 120 ? value : $"{value[..120]}…";
    }

    private static string JoinDv(string number, string digit) =>
        digit.Length == 0 ? number : $"{number}-{digit}";

    private static DateOnly? ParseDate(string value) =>
        DateOnly.TryParseExact(value, "ddMMyyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed
            : null;

    private static TimeOnly? ParseTime(string value) =>
        TimeOnly.TryParseExact(value, "HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed
            : null;

    private static int ParseCount(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : -1;

    private static bool IsDigits(ReadOnlySpan<char> value) =>
        !value.IsEmpty && value.IndexOfAnyExceptInRange('0', '9') < 0;

    private static void AddProblem(ICollection<string> problems, string problem)
    {
        if (problems.Count < MaximumProblems)
        {
            problems.Add(problem);
        }
    }

    private sealed class BatchBuilder(
        string number,
        string operationCode,
        string serviceCode,
        string layoutVersion,
        int headerLineNumber)
    {
        public string Number { get; } = number;
        public string OperationCode { get; } = operationCode;
        public string ServiceCode { get; } = serviceCode;
        public string LayoutVersion { get; } = layoutVersion;
        public int HeaderLineNumber { get; } = headerLineNumber;
        public int DetailCount { get; set; }
        public int DeclaredRecordCount { get; set; } = -1;
        public int ActualRecordCount { get; set; } = -1;

        public Cnab240Batch Build() => new(
            Number,
            OperationCode,
            ServiceCode,
            LayoutVersion,
            DetailCount,
            DeclaredRecordCount,
            ActualRecordCount);
    }
}
