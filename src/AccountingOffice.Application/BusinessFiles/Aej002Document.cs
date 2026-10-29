using System.Globalization;
using System.Text;

namespace AccountingOffice.Application.BusinessFiles;

internal sealed record Aej002Header(
    string EmployerName,
    string EmployerTaxId,
    DateOnly? InitialDate,
    DateOnly? FinalDate,
    DateTimeOffset? GeneratedAt,
    string LayoutVersion);

internal sealed record Aej002Rep(string Id, string Type, string Number);

internal sealed record Aej002Employee(string Id, string Cpf, string Name);

internal sealed record Aej002Schedule(
    string Code,
    long? DurationMinutes,
    IReadOnlyList<(string Entry, string Exit)> Pairs);

internal sealed record Aej002Punch(
    int LineNumber,
    string EmployeeId,
    DateTimeOffset? OccurredAt,
    string RepId,
    string Type,
    string Sequence,
    string Source,
    string ScheduleCode,
    string Reason);

internal sealed record Aej002Enrollment(string EmployeeId, string Registration);

internal sealed record Aej002Absence(
    string EmployeeId,
    string Type,
    DateOnly? Date,
    long? Minutes,
    string BankMovementType);

internal sealed record Aej002Program(
    string Name,
    string Version,
    string DeveloperTaxId,
    string DeveloperName,
    string DeveloperEmail);

internal sealed record Aej002Trailer(IReadOnlyDictionary<string, int> Counts);

internal sealed record Aej002Document(
    Aej002Header Header,
    IReadOnlyList<Aej002Rep> Reps,
    IReadOnlyList<Aej002Employee> Employees,
    IReadOnlyList<Aej002Schedule> Schedules,
    IReadOnlyList<Aej002Punch> Punches,
    IReadOnlyList<Aej002Enrollment> Enrollments,
    IReadOnlyList<Aej002Absence> Absences,
    IReadOnlyList<Aej002Program> Programs,
    Aej002Trailer? Trailer,
    bool SignaturePresent,
    bool DetachedSignatureDeclared,
    bool UsesCrLf,
    int BlankLineCount,
    int UnknownRecordCount,
    int InvalidRecordCount,
    IReadOnlyList<string> StructuralProblems);

internal static class Aej002Reader
{
    private const int MaximumBytes = 10_000_000;
    private const int MaximumLines = 250_000;
    private const int MaximumLineLength = 4_096;
    private const string DetachedSignatureMarker = "ASSINATURA_DIGITAL_EM_ARQUIVO_P7S";

    public static bool LooksLikeAej(ReadOnlySpan<byte> prefix)
    {
        var firstLine = FirstLine(prefix);
        if (!firstLine.StartsWith("01|", StringComparison.Ordinal))
        {
            return false;
        }

        var fields = firstLine.Split('|');
        return fields.Length == 10
            && fields[0] == "01"
            && fields[1] is "1" or "2"
            && fields[6].Length == 10
            && fields[7].Length == 10
            && fields[8].Length == 24
            && fields[9].Length == 3;
    }

    public static string DetectLayoutVersion(ReadOnlySpan<byte> prefix)
    {
        var fields = FirstLine(prefix).Split('|');
        return fields.Length == 10 && fields[9].Length == 3
            ? fields[9]
            : "não identificada";
    }

    public static async Task<Aej002Document> ReadAsync(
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
                throw new InvalidDataException("O AEJ excede o limite seguro de leitura desta versão.");
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }

        var text = Encoding.Latin1.GetString(buffer.GetBuffer(), 0, checked((int)buffer.Length));
        if (text.IndexOf('\0') >= 0)
        {
            throw new InvalidDataException("O AEJ contém bytes nulos inesperados.");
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
            throw new InvalidDataException("A quantidade de linhas do AEJ está fora do limite seguro.");
        }

        if (lines.Any(line => line.Length > MaximumLineLength))
        {
            throw new InvalidDataException("O AEJ contém uma linha maior que o limite seguro.");
        }

        var headerFields = lines[0].Split('|');
        if (headerFields.Length != 10 || headerFields[0] != "01" || headerFields[9] != "002")
        {
            throw new InvalidDataException("O cabeçalho não corresponde ao leiaute AEJ 002.");
        }

        var problems = new List<string>();
        ValidateHeader(headerFields, problems);
        var header = new Aej002Header(
            Clean(headerFields[5]),
            Clean(headerFields[2]),
            ParseDate(headerFields[6]),
            ParseDate(headerFields[7]),
            ParseDateTime(headerFields[8]),
            headerFields[9]);

        var reps = new List<Aej002Rep>();
        var employees = new List<Aej002Employee>();
        var schedules = new List<Aej002Schedule>();
        var punches = new List<Aej002Punch>();
        var enrollments = new List<Aej002Enrollment>();
        var absences = new List<Aej002Absence>();
        var programs = new List<Aej002Program>();
        Aej002Trailer? trailer = null;
        var signaturePresent = false;
        var detachedSignatureDeclared = false;
        var signatureRecordCount = 0;
        var blankLines = 0;
        var unknownRecords = 0;
        var invalidRecords = 0;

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
                signatureRecordCount++;
                var isExpectedMarker = line.Length == 100
                    && string.Equals(line.TrimEnd(), DetachedSignatureMarker, StringComparison.Ordinal);
                detachedSignatureDeclared = signatureRecordCount == 1 && isExpectedMarker;
                if (!isExpectedMarker || signatureRecordCount > 1)
                {
                    invalidRecords++;
                    AddProblem(problems, $"Linha {lineNumber}: registro de assinatura posterior ao trailer é inválido.");
                }

                continue;
            }

            var fields = line.Split('|');
            if (fields.Length == 0)
            {
                unknownRecords++;
                continue;
            }

            var valid = fields[0] switch
            {
                "02" => ParseRep(fields, reps, problems, lineNumber),
                "03" => ParseEmployee(fields, employees, problems, lineNumber),
                "04" => ParseSchedule(fields, schedules, problems, lineNumber),
                "05" => ParsePunch(fields, punches, problems, lineNumber),
                "06" => ParseEnrollment(fields, enrollments, problems, lineNumber),
                "07" => ParseAbsence(fields, absences, problems, lineNumber),
                "08" => ParseProgram(fields, programs, problems, lineNumber),
                "99" => ParseTrailer(fields, out trailer, problems, lineNumber),
                _ => false,
            };

            if (!valid)
            {
                invalidRecords++;
                if (fields[0] is not ("02" or "03" or "04" or "05" or "06" or "07" or "08" or "99"))
                {
                    unknownRecords++;
                    AddProblem(problems, $"Linha {lineNumber}: tipo de registro não reconhecido.");
                }
            }
        }

        if (programs.Count != 1)
        {
            AddProblem(problems, "O AEJ deve conter exatamente um registro 08 de identificação do PTRP.");
        }

        return new Aej002Document(
            header,
            reps,
            employees,
            schedules,
            punches,
            enrollments,
            absences,
            programs,
            trailer,
            signaturePresent,
            detachedSignatureDeclared,
            usesCrLf,
            blankLines,
            unknownRecords,
            invalidRecords,
            problems);
    }

    public static bool TrailerMatches(Aej002Document document)
    {
        if (document.Trailer is null)
        {
            return false;
        }

        var actual = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["01"] = 1,
            ["02"] = document.Reps.Count,
            ["03"] = document.Employees.Count,
            ["04"] = document.Schedules.Count,
            ["05"] = document.Punches.Count,
            ["06"] = document.Enrollments.Count,
            ["07"] = document.Absences.Count,
            ["08"] = document.Programs.Count,
        };
        return actual.All(pair => document.Trailer.Counts.GetValueOrDefault(pair.Key) == pair.Value);
    }

    public static IReadOnlyList<string> ReferenceProblems(Aej002Document document)
    {
        var problems = new List<string>();
        var repIds = UniqueIds(document.Reps.Select(rep => rep.Id), "REP", problems);
        var employeeIds = UniqueIds(document.Employees.Select(employee => employee.Id), "vínculo", problems);
        var scheduleCodes = UniqueIds(document.Schedules.Select(schedule => schedule.Code), "horário", problems);

        foreach (var punch in document.Punches)
        {
            if (!employeeIds.Contains(punch.EmployeeId))
            {
                AddProblem(problems, $"Linha {punch.LineNumber}: marcação referencia vínculo inexistente.");
            }

            if (punch.Source == "O" && (punch.RepId.Length == 0 || !repIds.Contains(punch.RepId)))
            {
                AddProblem(problems, $"Linha {punch.LineNumber}: marcação original não referencia um REP válido.");
            }

            if (punch.RepId.Length > 0 && !repIds.Contains(punch.RepId))
            {
                AddProblem(problems, $"Linha {punch.LineNumber}: marcação referencia REP inexistente.");
            }

            if (punch.Type == "E" && punch.Sequence == "001"
                && (punch.ScheduleCode.Length == 0 || !scheduleCodes.Contains(punch.ScheduleCode)))
            {
                AddProblem(problems, $"Linha {punch.LineNumber}: primeira entrada não referencia horário contratual válido.");
            }

            if (punch.ScheduleCode.Length > 0 && !scheduleCodes.Contains(punch.ScheduleCode))
            {
                AddProblem(problems, $"Linha {punch.LineNumber}: marcação referencia horário inexistente.");
            }

            if ((punch.Type == "D" || punch.Source == "I") && punch.Reason.Length == 0)
            {
                AddProblem(problems, $"Linha {punch.LineNumber}: marcação incluída ou desconsiderada não informa motivo.");
            }
        }

        foreach (var item in document.Enrollments.Where(item => !employeeIds.Contains(item.EmployeeId)))
        {
            AddProblem(problems, "Matrícula do eSocial referencia vínculo inexistente.");
        }

        foreach (var item in document.Absences.Where(item => !employeeIds.Contains(item.EmployeeId)))
        {
            AddProblem(problems, "Ausência ou banco de horas referencia vínculo inexistente.");
        }

        var repeatedCpfs = document.Employees
            .Where(employee => employee.Cpf.Length > 0)
            .GroupBy(employee => employee.Cpf, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .SelectMany(group => group.Select(employee => employee.Id))
            .ToHashSet(StringComparer.Ordinal);
        var enrolledIds = document.Enrollments.Select(item => item.EmployeeId).ToHashSet(StringComparer.Ordinal);
        if (repeatedCpfs.Any(id => !enrolledIds.Contains(id)))
        {
            AddProblem(problems, "Há CPF com múltiplos vínculos sem matrícula eSocial para todos os vínculos.");
        }

        return problems;
    }

    public static string MaskIdentifier(string? value) => Afd004Reader.MaskIdentifier(value);

    public static string FormatDate(DateOnly? value) => Afd004Reader.FormatDate(value);

    public static string FormatDateTime(DateTimeOffset? value) => Afd004Reader.FormatDateTime(value);

    private static string FirstLine(ReadOnlySpan<byte> prefix)
    {
        var text = Encoding.Latin1.GetString(prefix);
        var lineEnd = text.IndexOfAny(['\r', '\n']);
        return lineEnd >= 0 ? text[..lineEnd] : text;
    }

    private static bool ParseRep(
        string[] fields,
        ICollection<Aej002Rep> target,
        ICollection<string> problems,
        int lineNumber)
    {
        var valid = fields.Length == 4
            && IsNumeric(fields[1], 1, 9)
            && fields[2] is "1" or "2" or "3"
            && IsNumeric(fields[3], 17, 17);
        if (!valid)
        {
            AddProblem(problems, $"Linha {lineNumber}: registro 02 de REP inválido.");
            return false;
        }

        target.Add(new Aej002Rep(fields[1], fields[2], fields[3]));
        return true;
    }

    private static bool ParseEmployee(
        string[] fields,
        ICollection<Aej002Employee> target,
        ICollection<string> problems,
        int lineNumber)
    {
        var valid = fields.Length == 4
            && IsNumeric(fields[1], 1, 9)
            && IsNumeric(fields[2], 11, 11)
            && IsText(fields[3], 1, 150);
        if (!valid)
        {
            AddProblem(problems, $"Linha {lineNumber}: registro 03 de vínculo inválido.");
            return false;
        }

        target.Add(new Aej002Employee(fields[1], fields[2], Clean(fields[3])));
        return true;
    }

    private static bool ParseSchedule(
        string[] fields,
        ICollection<Aej002Schedule> target,
        ICollection<string> problems,
        int lineNumber)
    {
        var pairsValid = fields.Length >= 5 && (fields.Length - 3) % 2 == 0;
        var pairs = new List<(string Entry, string Exit)>();
        if (pairsValid)
        {
            for (var index = 3; index < fields.Length; index += 2)
            {
                var entry = fields[index];
                var exit = fields[index + 1];
                if ((entry.Length == 0) != (exit.Length == 0)
                    || (entry.Length > 0 && (!IsTime(entry) || !IsTime(exit))))
                {
                    pairsValid = false;
                    break;
                }

                if (entry.Length > 0)
                {
                    pairs.Add((entry, exit));
                }
            }
        }

        var valid = pairsValid
            && IsText(fields.ElementAtOrDefault(1), 1, 30)
            && IsNumeric(fields.ElementAtOrDefault(2), 1, 12)
            && pairs.Count > 0;
        if (!valid)
        {
            AddProblem(problems, $"Linha {lineNumber}: registro 04 de horário contratual inválido.");
            return false;
        }

        long? duration = long.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
        target.Add(new Aej002Schedule(Clean(fields[1]), duration, pairs));
        return true;
    }

    private static bool ParsePunch(
        string[] fields,
        ICollection<Aej002Punch> target,
        ICollection<string> problems,
        int lineNumber)
    {
        var valid = fields.Length == 9
            && IsNumeric(fields[1], 1, 9)
            && ParseDateTime(fields[2]) is not null
            && (fields[3].Length == 0 || IsNumeric(fields[3], 1, 9))
            && fields[4] is "E" or "S" or "D"
            && IsNumeric(fields[5], 3, 3)
            && fields[6] is "O" or "I" or "P" or "X" or "T"
            && IsText(fields[7], 0, 30)
            && IsText(fields[8], 0, 150);
        if (!valid)
        {
            AddProblem(problems, $"Linha {lineNumber}: registro 05 de marcação inválido.");
            return false;
        }

        target.Add(new Aej002Punch(
            lineNumber,
            fields[1],
            ParseDateTime(fields[2]),
            fields[3],
            fields[4],
            fields[5],
            fields[6],
            Clean(fields[7]),
            Clean(fields[8])));
        return true;
    }

    private static bool ParseEnrollment(
        string[] fields,
        ICollection<Aej002Enrollment> target,
        ICollection<string> problems,
        int lineNumber)
    {
        var valid = fields.Length == 3
            && IsNumeric(fields[1], 1, 9)
            && IsText(fields[2], 1, 30);
        if (!valid)
        {
            AddProblem(problems, $"Linha {lineNumber}: registro 06 de matrícula inválido.");
            return false;
        }

        target.Add(new Aej002Enrollment(fields[1], Clean(fields[2])));
        return true;
    }

    private static bool ParseAbsence(
        string[] fields,
        ICollection<Aej002Absence> target,
        ICollection<string> problems,
        int lineNumber)
    {
        var isBank = fields.ElementAtOrDefault(2) == "3";
        var valid = fields.Length == 6
            && IsNumeric(fields[1], 1, 9)
            && fields[2] is "1" or "2" or "3" or "4"
            && ParseDate(fields[3]) is not null
            && (!isBank || IsNumeric(fields[4], 1, 12))
            && (isBank ? fields[5] is "1" or "2" : fields[5].Length == 0)
            && (isBank || fields[4].Length == 0 || IsNumeric(fields[4], 1, 12));
        if (!valid)
        {
            AddProblem(problems, $"Linha {lineNumber}: registro 07 de ausência ou banco de horas inválido.");
            return false;
        }

        long? minutes = long.TryParse(fields[4], NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
        target.Add(new Aej002Absence(fields[1], fields[2], ParseDate(fields[3]), minutes, fields[5]));
        return true;
    }

    private static bool ParseProgram(
        string[] fields,
        ICollection<Aej002Program> target,
        ICollection<string> problems,
        int lineNumber)
    {
        var valid = fields.Length == 7
            && IsText(fields[1], 1, 150)
            && IsText(fields[2], 1, 8)
            && fields[3] is "1" or "2"
            && IsNumeric(fields[4], fields[3] == "1" ? 14 : 11, fields[3] == "1" ? 14 : 11)
            && IsText(fields[5], 1, 150)
            && IsText(fields[6], 1, 50)
            && fields[6].Contains('@');
        if (!valid)
        {
            AddProblem(problems, $"Linha {lineNumber}: registro 08 de PTRP inválido.");
            return false;
        }

        target.Add(new Aej002Program(Clean(fields[1]), Clean(fields[2]), fields[4], Clean(fields[5]), Clean(fields[6])));
        return true;
    }

    private static bool ParseTrailer(
        string[] fields,
        out Aej002Trailer? trailer,
        ICollection<string> problems,
        int lineNumber)
    {
        trailer = null;
        var valid = fields.Length == 9 && fields.Skip(1).All(value => IsNumeric(value, 1, 9));
        if (!valid)
        {
            AddProblem(problems, $"Linha {lineNumber}: trailer 99 inválido.");
            return false;
        }

        var counts = Enumerable.Range(1, 8).ToDictionary(
            index => index.ToString("00", CultureInfo.InvariantCulture),
            index => int.Parse(fields[index], CultureInfo.InvariantCulture),
            StringComparer.Ordinal);
        trailer = new Aej002Trailer(counts);
        return true;
    }

    private static void ValidateHeader(string[] fields, ICollection<string> problems)
    {
        if (fields[1] is not ("1" or "2")
            || !IsNumeric(fields[2], fields[1] == "1" ? 14 : 11, fields[1] == "1" ? 14 : 11)
            || (fields[3].Length > 0 && !IsNumeric(fields[3], 14, 14))
            || (fields[4].Length > 0 && !IsNumeric(fields[4], 12, 12))
            || !IsText(fields[5], 1, 150)
            || ParseDate(fields[6]) is null
            || ParseDate(fields[7]) is null
            || ParseDateTime(fields[8]) is null)
        {
            AddProblem(problems, "Cabeçalho 01 contém campo inválido.");
        }

        var initial = ParseDate(fields[6]);
        var final = ParseDate(fields[7]);
        if (initial is not null && final is not null && initial.Value > final.Value)
        {
            AddProblem(problems, "Período do AEJ possui data inicial posterior à data final.");
        }
    }

    private static DateOnly? ParseDate(string value) =>
        DateOnly.TryParseExact(
            value,
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsed)
            ? parsed
            : null;

    private static DateTimeOffset? ParseDateTime(string value)
    {
        if (value.Length != 24 || value[19] is not ('+' or '-') || value[17..19] != "00")
        {
            return null;
        }

        var normalized = value.Insert(22, ":");
        return DateTimeOffset.TryParseExact(
            normalized,
            "yyyy-MM-dd'T'HH:mm:sszzz",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsed)
            ? parsed
            : null;
    }

    private static bool IsTime(string value) =>
        value.Length == 4
        && int.TryParse(value[..2], NumberStyles.None, CultureInfo.InvariantCulture, out var hour)
        && int.TryParse(value[2..], NumberStyles.None, CultureInfo.InvariantCulture, out var minute)
        && hour is >= 0 and <= 23
        && minute is >= 0 and <= 59;

    private static bool IsNumeric(string? value, int minimum, int maximum) =>
        value is not null
        && value.Length >= minimum
        && value.Length <= maximum
        && value.All(char.IsAsciiDigit);

    private static bool IsText(string? value, int minimum, int maximum) =>
        value is not null && value.Length >= minimum && value.Length <= maximum;

    private static string Clean(string value) => value.Trim();

    private static bool UsesOnlyCrLf(string text)
    {
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] == '\r')
            {
                if (index + 1 >= text.Length || text[index + 1] != '\n')
                {
                    return false;
                }

                index++;
            }
            else if (text[index] == '\n')
            {
                return false;
            }
        }

        return true;
    }

    private static HashSet<string> UniqueIds(
        IEnumerable<string> values,
        string label,
        ICollection<string> problems)
    {
        var unique = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in values)
        {
            if (!unique.Add(value))
            {
                AddProblem(problems, $"Identificador duplicado de {label}.");
            }
        }

        return unique;
    }

    private static void AddProblem(ICollection<string> problems, string problem)
    {
        if (problems.Count < 100 && !problems.Contains(problem, StringComparer.Ordinal))
        {
            problems.Add(problem);
        }
    }
}
