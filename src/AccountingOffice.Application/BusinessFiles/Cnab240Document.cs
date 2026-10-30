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

internal sealed record Cnab240CollectionReturn(
    string BatchNumber,
    string MovementCode,
    string BeneficiaryAgency,
    string BeneficiaryAccount,
    string OurNumber,
    string WalletCode,
    string DocumentNumber,
    DateOnly? DueDate,
    decimal? NominalValue,
    string CollectingBank,
    string CollectingAgency,
    string CompanyReference,
    string CurrencyCode,
    string PayerRegistration,
    string PayerName,
    decimal? FeeAmount,
    string OccurrenceReason,
    bool HasSegmentU,
    decimal? InterestAndCharges,
    decimal? Discount,
    decimal? Rebate,
    decimal? Iof,
    decimal? PaidAmount,
    decimal? NetAmount,
    decimal? OtherExpenses,
    decimal? OtherCredits,
    DateOnly? OccurredOn,
    DateOnly? CreditedOn);

internal sealed record Cnab240CollectionRemittance(
    string BatchNumber,
    string MovementCode,
    string BeneficiaryAgency,
    string BeneficiaryAccount,
    string OurNumber,
    string WalletCode,
    string DocumentNumber,
    DateOnly? DueDate,
    decimal? NominalValue,
    string CompanyReference,
    string CurrencyCode,
    bool RequiresSegmentQ,
    bool HasSegmentQ,
    string PayerRegistration,
    string PayerName,
    string PayerCity,
    string PayerState);

internal sealed record Cnab240Document(
    Cnab240Header Header,
    IReadOnlyList<Cnab240Batch> Batches,
    IReadOnlyList<Cnab240Detail> Details,
    IReadOnlyList<Cnab240CollectionReturn> CollectionReturns,
    IReadOnlyList<Cnab240CollectionRemittance> CollectionRemittances,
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
        var collectionReturns = new List<Cnab240CollectionReturn>();
        var collectionRemittances = new List<Cnab240CollectionRemittance>();
        CollectionReturnBuilder? pendingCollectionReturn = null;
        CollectionRemittanceBuilder? pendingCollectionRemittance = null;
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
                    CompletePendingCollectionReturn(
                        ref pendingCollectionReturn,
                        collectionReturns,
                        problems);
                    CompletePendingCollectionRemittance(
                        ref pendingCollectionRemittance,
                        collectionRemittances,
                        problems);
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

                    var segment = Field(line, 14, 14);
                    var movementCode = Field(line, 16, 17);
                    details.Add(new Cnab240Detail(
                        lineNumber,
                        batchNumber,
                        sequence,
                        segment,
                        movementCode));
                    if (segment is "T" or "U")
                    {
                        if (header.DirectionCode != "2")
                        {
                            AddProblem(problems, $"Segmento {segment} de retorno encontrado em arquivo não declarado como retorno.");
                        }

                        if (segment == "T")
                        {
                            CompletePendingCollectionReturn(
                                ref pendingCollectionReturn,
                                collectionReturns,
                                problems);
                            pendingCollectionReturn = ParseSegmentT(
                                line,
                                batchNumber,
                                movementCode,
                                lineNumber,
                                problems);
                        }
                        else if (pendingCollectionReturn is null)
                        {
                            AddProblem(problems, $"Segmento U na linha {lineNumber} não possui segmento T anterior.");
                        }
                        else
                        {
                            ParseSegmentU(
                                line,
                                batchNumber,
                                movementCode,
                                lineNumber,
                                pendingCollectionReturn,
                                problems);
                            collectionReturns.Add(pendingCollectionReturn.Build());
                            pendingCollectionReturn = null;
                        }
                    }
                    else if (segment is "P" or "Q")
                    {
                        if (header.DirectionCode != "1")
                        {
                            AddProblem(problems, $"Segmento {segment} de remessa encontrado em arquivo não declarado como remessa.");
                        }

                        if (segment == "P")
                        {
                            CompletePendingCollectionRemittance(
                                ref pendingCollectionRemittance,
                                collectionRemittances,
                                problems);
                            pendingCollectionRemittance = ParseSegmentP(
                                line,
                                batchNumber,
                                movementCode,
                                lineNumber,
                                problems);
                        }
                        else if (pendingCollectionRemittance is null)
                        {
                            AddProblem(problems, $"Segmento Q na linha {lineNumber} não possui segmento P anterior.");
                        }
                        else
                        {
                            ParseSegmentQ(
                                line,
                                batchNumber,
                                movementCode,
                                lineNumber,
                                pendingCollectionRemittance,
                                problems);
                            collectionRemittances.Add(pendingCollectionRemittance.Build());
                            pendingCollectionRemittance = null;
                        }
                    }
                    break;
                case '5':
                    CompletePendingCollectionReturn(
                        ref pendingCollectionReturn,
                        collectionReturns,
                        problems);
                    CompletePendingCollectionRemittance(
                        ref pendingCollectionRemittance,
                        collectionRemittances,
                        problems);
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

        CompletePendingCollectionReturn(
            ref pendingCollectionReturn,
            collectionReturns,
            problems);
        CompletePendingCollectionRemittance(
            ref pendingCollectionRemittance,
            collectionRemittances,
            problems);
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
            collectionReturns,
            collectionRemittances,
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
        "R" => "Arquivo remessa",
        "T" => "Arquivo retorno",
        _ => code.Length == 0 ? "Não informada" : $"Código {code}",
    };

    public static string ReturnMovement(string code) => code switch
    {
        "02" => "Entrada confirmada",
        "03" => "Entrada rejeitada",
        "04" => "Transferência de carteira/entrada",
        "05" => "Transferência de carteira/baixa",
        "06" => "Liquidação",
        "07" => "Instrução de desconto confirmada",
        "08" => "Cancelamento do desconto confirmado",
        "09" => "Baixa",
        "11" => "Título em carteira",
        "12" => "Instrução de abatimento confirmada",
        "13" => "Cancelamento de abatimento confirmado",
        "14" => "Alteração de vencimento confirmada",
        "17" => "Liquidação após baixa ou de título não registrado",
        "26" => "Instrução rejeitada",
        "28" => "Débito de tarifas/custas",
        "30" => "Alteração de dados rejeitada",
        "51" => "Título DDA reconhecido pelo pagador",
        "52" => "Título DDA não reconhecido pelo pagador",
        "53" => "Título DDA recusado pela CIP",
        _ => code.Length == 0 ? "Não informado" : $"Código {code}",
    };

    public static string RemittanceMovement(string code) => code switch
    {
        "01" => "Entrada de títulos",
        "02" => "Pedido de baixa",
        "04" => "Concessão de abatimento",
        "05" => "Cancelamento de abatimento",
        "06" => "Alteração de vencimento",
        "07" => "Concessão de desconto",
        "08" => "Cancelamento de desconto",
        "09" => "Protestar",
        "10" => "Sustar protesto e manter em carteira",
        "11" => "Sustar protesto e baixar título",
        "31" => "Alteração de outros dados",
        "40" => "Alteração de modalidade",
        "41" => "Cancelar protesto",
        "42" => "Alteração de espécie",
        "47" => "Alteração do valor nominal",
        _ => code.Length == 0 ? "Não informado" : $"Código {code}",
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

    public static string FormatMoney(decimal? value) =>
        value?.ToString("C", CultureInfo.GetCultureInfo("pt-BR")) ?? "Não informado";

    private static CollectionReturnBuilder ParseSegmentT(
        string line,
        string batchNumber,
        string movementCode,
        int lineNumber,
        ICollection<string> problems)
    {
        var builder = new CollectionReturnBuilder(
            batchNumber,
            movementCode,
            JoinDv(Field(line, 18, 22), Field(line, 23, 23)),
            JoinDv(Field(line, 24, 35), Field(line, 36, 36)),
            Field(line, 38, 57),
            Field(line, 58, 58),
            Field(line, 59, 73),
            ParseDate(Field(line, 74, 81)),
            ParseAmount(Field(line, 82, 96)),
            Field(line, 97, 99),
            JoinDv(Field(line, 100, 104), Field(line, 105, 105)),
            LimitedField(line, 106, 130),
            Field(line, 131, 132),
            Field(line, 134, 148),
            LimitedField(line, 149, 188),
            ParseAmount(Field(line, 199, 213)),
            Field(line, 214, 223));

        if (builder.OurNumber.Length == 0
            || builder.DocumentNumber.Length == 0
            || builder.DueDate is null
            || builder.NominalValue is null
            || builder.PayerRegistration.Length == 0)
        {
            AddProblem(problems, $"Segmento T na linha {lineNumber} possui campo obrigatório ausente ou inválido.");
        }

        return builder;
    }

    private static CollectionRemittanceBuilder ParseSegmentP(
        string line,
        string batchNumber,
        string movementCode,
        int lineNumber,
        ICollection<string> problems)
    {
        var builder = new CollectionRemittanceBuilder(
            batchNumber,
            movementCode,
            JoinDv(Field(line, 18, 22), Field(line, 23, 23)),
            JoinDv(Field(line, 24, 35), Field(line, 36, 36)),
            Field(line, 38, 57),
            Field(line, 58, 58),
            Field(line, 63, 77),
            ParseDate(Field(line, 78, 85)),
            ParseAmount(Field(line, 86, 100)),
            LimitedField(line, 196, 220),
            Field(line, 228, 229),
            movementCode == "01");

        if (builder.OurNumber.Length == 0
            || builder.DocumentNumber.Length == 0
            || builder.DueDate is null
            || builder.NominalValue is null
            || builder.CurrencyCode.Length == 0)
        {
            AddProblem(problems, $"Segmento P na linha {lineNumber} possui campo obrigatório ausente ou inválido.");
        }

        return builder;
    }

    private static void ParseSegmentQ(
        string line,
        string batchNumber,
        string movementCode,
        int lineNumber,
        CollectionRemittanceBuilder builder,
        ICollection<string> problems)
    {
        if (!string.Equals(builder.BatchNumber, batchNumber, StringComparison.Ordinal))
        {
            AddProblem(problems, $"Segmentos P e Q do título encerrado na linha {lineNumber} pertencem a lotes diferentes.");
        }

        if (!string.Equals(builder.MovementCode, movementCode, StringComparison.Ordinal))
        {
            AddProblem(problems, $"Segmentos P e Q do título encerrado na linha {lineNumber} possuem movimentos diferentes.");
        }

        builder.HasSegmentQ = true;
        builder.PayerRegistration = Field(line, 19, 33);
        builder.PayerName = LimitedField(line, 34, 73);
        builder.PayerCity = LimitedField(line, 137, 151);
        builder.PayerState = Field(line, 152, 153);
        if (builder.PayerRegistration.Length == 0 || builder.PayerName.Length == 0)
        {
            AddProblem(problems, $"Segmento Q na linha {lineNumber} não identifica corretamente o pagador.");
        }
    }

    private static void ParseSegmentU(
        string line,
        string batchNumber,
        string movementCode,
        int lineNumber,
        CollectionReturnBuilder builder,
        ICollection<string> problems)
    {
        if (!string.Equals(builder.BatchNumber, batchNumber, StringComparison.Ordinal))
        {
            AddProblem(problems, $"Segmentos T e U do título encerrado na linha {lineNumber} pertencem a lotes diferentes.");
        }

        if (!string.Equals(builder.MovementCode, movementCode, StringComparison.Ordinal))
        {
            AddProblem(problems, $"Segmentos T e U do título encerrado na linha {lineNumber} possuem movimentos diferentes.");
        }

        builder.HasSegmentU = true;
        builder.InterestAndCharges = ParseAmount(Field(line, 18, 32));
        builder.Discount = ParseAmount(Field(line, 33, 47));
        builder.Rebate = ParseAmount(Field(line, 48, 62));
        builder.Iof = ParseAmount(Field(line, 63, 77));
        builder.PaidAmount = ParseAmount(Field(line, 78, 92));
        builder.NetAmount = ParseAmount(Field(line, 93, 107));
        builder.OtherExpenses = ParseAmount(Field(line, 108, 122));
        builder.OtherCredits = ParseAmount(Field(line, 123, 137));
        builder.OccurredOn = ParseOptionalDate(Field(line, 138, 145));
        builder.CreditedOn = ParseOptionalDate(Field(line, 146, 153));
        if (builder.InterestAndCharges is null
            || builder.Discount is null
            || builder.Rebate is null
            || builder.Iof is null
            || builder.PaidAmount is null
            || builder.NetAmount is null
            || builder.OtherExpenses is null
            || builder.OtherCredits is null)
        {
            AddProblem(problems, $"Segmento U na linha {lineNumber} possui valor numérico ausente ou inválido.");
        }
    }

    private static void CompletePendingCollectionReturn(
        ref CollectionReturnBuilder? pending,
        ICollection<Cnab240CollectionReturn> collectionReturns,
        ICollection<string> problems)
    {
        if (pending is null)
        {
            return;
        }

        AddProblem(problems, $"Segmento T do lote {pending.BatchNumber} não possui segmento U correspondente.");
        collectionReturns.Add(pending.Build());
        pending = null;
    }

    private static void CompletePendingCollectionRemittance(
        ref CollectionRemittanceBuilder? pending,
        ICollection<Cnab240CollectionRemittance> collectionRemittances,
        ICollection<string> problems)
    {
        if (pending is null)
        {
            return;
        }

        if (pending.RequiresSegmentQ)
        {
            AddProblem(problems, $"Segmento P de entrada do lote {pending.BatchNumber} não possui segmento Q correspondente.");
        }

        collectionRemittances.Add(pending.Build());
        pending = null;
    }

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

    private static DateOnly? ParseOptionalDate(string value) =>
        string.IsNullOrWhiteSpace(value) || value == "00000000"
            ? null
            : ParseDate(value);

    private static decimal? ParseAmount(string value)
    {
        if (!IsDigits(value.AsSpan())
            || !decimal.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
        {
            return null;
        }

        return parsed / 100m;
    }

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

    private sealed class CollectionReturnBuilder(
        string batchNumber,
        string movementCode,
        string beneficiaryAgency,
        string beneficiaryAccount,
        string ourNumber,
        string walletCode,
        string documentNumber,
        DateOnly? dueDate,
        decimal? nominalValue,
        string collectingBank,
        string collectingAgency,
        string companyReference,
        string currencyCode,
        string payerRegistration,
        string payerName,
        decimal? feeAmount,
        string occurrenceReason)
    {
        public string BatchNumber { get; } = batchNumber;
        public string MovementCode { get; } = movementCode;
        public string BeneficiaryAgency { get; } = beneficiaryAgency;
        public string BeneficiaryAccount { get; } = beneficiaryAccount;
        public string OurNumber { get; } = ourNumber;
        public string WalletCode { get; } = walletCode;
        public string DocumentNumber { get; } = documentNumber;
        public DateOnly? DueDate { get; } = dueDate;
        public decimal? NominalValue { get; } = nominalValue;
        public string CollectingBank { get; } = collectingBank;
        public string CollectingAgency { get; } = collectingAgency;
        public string CompanyReference { get; } = companyReference;
        public string CurrencyCode { get; } = currencyCode;
        public string PayerRegistration { get; } = payerRegistration;
        public string PayerName { get; } = payerName;
        public decimal? FeeAmount { get; } = feeAmount;
        public string OccurrenceReason { get; } = occurrenceReason;
        public bool HasSegmentU { get; set; }
        public decimal? InterestAndCharges { get; set; }
        public decimal? Discount { get; set; }
        public decimal? Rebate { get; set; }
        public decimal? Iof { get; set; }
        public decimal? PaidAmount { get; set; }
        public decimal? NetAmount { get; set; }
        public decimal? OtherExpenses { get; set; }
        public decimal? OtherCredits { get; set; }
        public DateOnly? OccurredOn { get; set; }
        public DateOnly? CreditedOn { get; set; }

        public Cnab240CollectionReturn Build() => new(
            BatchNumber,
            MovementCode,
            BeneficiaryAgency,
            BeneficiaryAccount,
            OurNumber,
            WalletCode,
            DocumentNumber,
            DueDate,
            NominalValue,
            CollectingBank,
            CollectingAgency,
            CompanyReference,
            CurrencyCode,
            PayerRegistration,
            PayerName,
            FeeAmount,
            OccurrenceReason,
            HasSegmentU,
            InterestAndCharges,
            Discount,
            Rebate,
            Iof,
            PaidAmount,
            NetAmount,
            OtherExpenses,
            OtherCredits,
            OccurredOn,
            CreditedOn);
    }

    private sealed class CollectionRemittanceBuilder(
        string batchNumber,
        string movementCode,
        string beneficiaryAgency,
        string beneficiaryAccount,
        string ourNumber,
        string walletCode,
        string documentNumber,
        DateOnly? dueDate,
        decimal? nominalValue,
        string companyReference,
        string currencyCode,
        bool requiresSegmentQ)
    {
        public string BatchNumber { get; } = batchNumber;
        public string MovementCode { get; } = movementCode;
        public string BeneficiaryAgency { get; } = beneficiaryAgency;
        public string BeneficiaryAccount { get; } = beneficiaryAccount;
        public string OurNumber { get; } = ourNumber;
        public string WalletCode { get; } = walletCode;
        public string DocumentNumber { get; } = documentNumber;
        public DateOnly? DueDate { get; } = dueDate;
        public decimal? NominalValue { get; } = nominalValue;
        public string CompanyReference { get; } = companyReference;
        public string CurrencyCode { get; } = currencyCode;
        public bool RequiresSegmentQ { get; } = requiresSegmentQ;
        public bool HasSegmentQ { get; set; }
        public string PayerRegistration { get; set; } = string.Empty;
        public string PayerName { get; set; } = string.Empty;
        public string PayerCity { get; set; } = string.Empty;
        public string PayerState { get; set; } = string.Empty;

        public Cnab240CollectionRemittance Build() => new(
            BatchNumber,
            MovementCode,
            BeneficiaryAgency,
            BeneficiaryAccount,
            OurNumber,
            WalletCode,
            DocumentNumber,
            DueDate,
            NominalValue,
            CompanyReference,
            CurrencyCode,
            RequiresSegmentQ,
            HasSegmentQ,
            PayerRegistration,
            PayerName,
            PayerCity,
            PayerState);
    }
}
