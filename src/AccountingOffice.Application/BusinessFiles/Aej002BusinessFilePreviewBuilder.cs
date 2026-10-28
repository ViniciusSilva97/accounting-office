using System.Globalization;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class Aej002BusinessFilePreviewBuilder : IBusinessFilePreviewBuilder
{
    private const int MaximumRows = 200;

    public string Name => nameof(Aej002BusinessFilePreviewBuilder);
    public string Version => "1.0.0";
    public int Priority => 95;

    public bool CanBuild(BusinessFileProbe probe) =>
        Aej002Reader.LooksLikeAej(probe.Prefix.Span)
        && string.Equals(
            Aej002Reader.DetectLayoutVersion(probe.Prefix.Span),
            "002",
            StringComparison.Ordinal);

    public async Task<BusinessFilePreview> BuildAsync(
        BusinessFilePreviewInput input,
        CancellationToken cancellationToken)
    {
        var document = await Aej002Reader.ReadAsync(input.Content, cancellationToken);
        var header = document.Header;
        var referenceProblems = Aej002Reader.ReferenceProblems(document);
        var program = document.Programs.FirstOrDefault();

        var sections = new List<BusinessFilePreviewSection>
        {
            new("Identificação do arquivo", CompactFields(
                new("Documento", "Arquivo Eletrônico de Jornada — AEJ", true),
                new("Leiaute", header.LayoutVersion, true),
                new("Empregador", Display(header.EmployerName), true),
                new("CNPJ/CPF", Aej002Reader.MaskIdentifier(header.EmployerTaxId)),
                new("Período", $"{Aej002Reader.FormatDate(header.InitialDate)} a {Aej002Reader.FormatDate(header.FinalDate)}"),
                new("Geração", Aej002Reader.FormatDateTime(header.GeneratedAt)))),
            new("Programa de tratamento declarado", CompactFields(
                new("PTRP", Display(program?.Name), true),
                new("Versão", Display(program?.Version)),
                new("Desenvolvedor", Display(program?.DeveloperName)),
                new("CNPJ/CPF do desenvolvedor", Aej002Reader.MaskIdentifier(program?.DeveloperTaxId)),
                new("Assinatura", SignatureLabel(document)))),
            new("Resumo da jornada", CompactFields(
                new("Vínculos", Count(document.Employees.Count), true),
                new("Marcações", Count(document.Punches.Count), true),
                new("Horários contratuais", Count(document.Schedules.Count)),
                new("REPs utilizados", Count(document.Reps.Count)),
                new("Ausências/banco de horas", Count(document.Absences.Count)),
                new("Marcações sensíveis", Count(document.Punches.Count(IsSensitive))))),
            new("Conferências técnicas", CompactFields(
                new("Trailer", Aej002Reader.TrailerMatches(document) ? "Contagens compatíveis" : "Ausente ou divergente", true),
                new("Referências internas", referenceProblems.Count == 0 ? "Compatíveis" : $"{referenceProblems.Count} divergência(s)", true),
                new("Terminação das linhas", document.UsesCrLf ? "CRLF compatível" : "Diferente do leiaute"),
                new("Estrutura", document.StructuralProblems.Count == 0 && document.InvalidRecordCount == 0
                    ? "Compatível na inspeção inicial"
                    : "Com problemas"))),
        };

        var tables = new List<BusinessFilePreviewTable>();
        AddPunchesTable(tables, document);
        AddSchedulesTable(tables, document);
        AddAbsencesTable(tables, document);
        AddRepsTable(tables, document);
        AddEnrollmentsTable(tables, document);

        return new BusinessFilePreview(
            "AEJ",
            "Arquivo Eletrônico de Jornada",
            $"{Aej002Reader.FormatDate(header.InitialDate)} a {Aej002Reader.FormatDate(header.FinalDate)} · leiaute {header.LayoutVersion}",
            Name,
            Version,
            sections,
            tables,
            "Esta visualização organiza os dados declarados no AEJ original. Ela não substitui o arquivo oficial, o AFD, o P7S ou o espelho de ponto; não valida a assinatura CAdES, não calcula jornada, horas extras ou folha, não altera marcações e não conclui regularidade trabalhista.",
            "aej");
    }

    private static void AddPunchesTable(
        ICollection<BusinessFilePreviewTable> tables,
        Aej002Document document)
    {
        var employees = EmployeeMap(document);
        var rows = document.Punches
            .Take(MaximumRows)
            .Select(punch =>
            {
                employees.TryGetValue(punch.EmployeeId, out var employee);
                return (IReadOnlyList<string>)[
                    Aej002Reader.FormatDateTime(punch.OccurredAt),
                    Display(employee?.Name),
                    Aej002Reader.MaskIdentifier(employee?.Cpf),
                    PunchType(punch.Type),
                    punch.Sequence,
                    PunchSource(punch.Source),
                    Display(punch.ScheduleCode),
                    Display(punch.Reason)];
            })
            .ToArray();
        if (rows.Length > 0)
        {
            tables.Add(new BusinessFilePreviewTable(
                "Marcações de jornada",
                ["Data e hora", "Trabalhador", "CPF", "Tipo", "Par", "Fonte", "Horário", "Motivo"],
                rows,
                document.Punches.Count > MaximumRows
                    ? $"Exibindo as primeiras {MaximumRows} de {document.Punches.Count} marcações. Baixe o original para conferência completa."
                    : "As fontes diferentes de Original exigem conferência humana; a tela não apura horas."));
        }
    }

    private static void AddSchedulesTable(
        ICollection<BusinessFilePreviewTable> tables,
        Aej002Document document)
    {
        var rows = document.Schedules
            .Take(MaximumRows)
            .Select(schedule => (IReadOnlyList<string>)[
                schedule.Code,
                schedule.DurationMinutes?.ToString(CultureInfo.InvariantCulture) ?? "Não informado",
                string.Join(" · ", schedule.Pairs.Select((pair, index) =>
                    $"{index + 1}: {FormatTime(pair.Entry)}–{FormatTime(pair.Exit)}"))])
            .ToArray();
        if (rows.Length > 0)
        {
            tables.Add(new BusinessFilePreviewTable(
                "Horários contratuais",
                ["Código", "Duração diária (min)", "Pares de entrada e saída"],
                rows,
                "A duração é a declarada pelo PTRP; o sistema não recalcula jornada nem redução noturna."));
        }
    }

    private static void AddAbsencesTable(
        ICollection<BusinessFilePreviewTable> tables,
        Aej002Document document)
    {
        var employees = EmployeeMap(document);
        var rows = document.Absences
            .Take(MaximumRows)
            .Select(item =>
            {
                employees.TryGetValue(item.EmployeeId, out var employee);
                return (IReadOnlyList<string>)[
                    Aej002Reader.FormatDate(item.Date),
                    Display(employee?.Name),
                    Aej002Reader.MaskIdentifier(employee?.Cpf),
                    AbsenceType(item.Type),
                    item.Minutes?.ToString(CultureInfo.InvariantCulture) ?? "—",
                    BankMovement(item.BankMovementType)];
            })
            .ToArray();
        if (rows.Length > 0)
        {
            tables.Add(new BusinessFilePreviewTable(
                "Ausências e banco de horas",
                ["Data", "Trabalhador", "CPF", "Evento", "Minutos", "Movimento"],
                rows));
        }
    }

    private static void AddRepsTable(
        ICollection<BusinessFilePreviewTable> tables,
        Aej002Document document)
    {
        var rows = document.Reps
            .Take(MaximumRows)
            .Select(rep => (IReadOnlyList<string>)[
                rep.Id,
                rep.Type switch { "1" => "REP-C", "2" => "REP-A", "3" => "REP-P", _ => "Não reconhecido" },
                Aej002Reader.MaskIdentifier(rep.Number)])
            .ToArray();
        if (rows.Length > 0)
        {
            tables.Add(new BusinessFilePreviewTable(
                "Registradores declarados",
                ["ID no AEJ", "Tipo", "Número/registro mascarado"],
                rows));
        }
    }

    private static void AddEnrollmentsTable(
        ICollection<BusinessFilePreviewTable> tables,
        Aej002Document document)
    {
        var employees = EmployeeMap(document);
        var rows = document.Enrollments
            .Take(MaximumRows)
            .Select(item =>
            {
                employees.TryGetValue(item.EmployeeId, out var employee);
                return (IReadOnlyList<string>)[
                    Display(employee?.Name),
                    Aej002Reader.MaskIdentifier(employee?.Cpf),
                    Aej002Reader.MaskIdentifier(item.Registration)];
            })
            .ToArray();
        if (rows.Length > 0)
        {
            tables.Add(new BusinessFilePreviewTable(
                "Matrículas de vínculos múltiplos",
                ["Trabalhador", "CPF", "Matrícula eSocial mascarada"],
                rows));
        }
    }

    private static IReadOnlyList<BusinessFilePreviewField> CompactFields(
        params BusinessFilePreviewField[] fields) =>
        fields.Where(field => field.Value != "Não informado").ToArray();

    private static IReadOnlyDictionary<string, Aej002Employee> EmployeeMap(Aej002Document document) =>
        document.Employees
            .GroupBy(employee => employee.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

    private static string Display(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "Não informado" : value.Trim();

    private static string Count(int value) => value.ToString("N0", CultureInfo.GetCultureInfo("pt-BR"));

    private static bool IsSensitive(Aej002Punch punch) =>
        punch.Type == "D" || punch.Source is "I" or "P" or "X";

    private static string SignatureLabel(Aej002Document document) =>
        document.DetachedSignatureDeclared
            ? "P7S destacado declarado — não validado"
            : document.SignaturePresent
                ? "Registro não padronizado — não validado"
                : "Não localizada";

    private static string PunchType(string value) => value switch
    {
        "E" => "Entrada",
        "S" => "Saída",
        "D" => "Desconsiderada",
        _ => "Não reconhecido",
    };

    private static string PunchSource(string value) => value switch
    {
        "O" => "Original do REP",
        "I" => "Incluída manualmente",
        "P" => "Pré-assinalada",
        "X" => "Ponto por exceção",
        "T" => "Outra fonte",
        _ => "Não reconhecida",
    };

    private static string AbsenceType(string value) => value switch
    {
        "1" => "DSR",
        "2" => "Falta não justificada",
        "3" => "Banco de horas",
        "4" => "Folga compensatória de feriado",
        _ => "Não reconhecido",
    };

    private static string BankMovement(string value) => value switch
    {
        "1" => "Inclusão",
        "2" => "Compensação",
        _ => "—",
    };

    private static string FormatTime(string value) =>
        value.Length == 4 ? $"{value[..2]}:{value[2..]}" : value;
}
