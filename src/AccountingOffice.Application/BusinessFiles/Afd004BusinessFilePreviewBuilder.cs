using System.Globalization;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class Afd004BusinessFilePreviewBuilder : IBusinessFilePreviewBuilder
{
    private const int MaximumRows = 200;

    public string Name => nameof(Afd004BusinessFilePreviewBuilder);
    public string Version => "1.0.0";
    public int Priority => 90;

    public bool CanBuild(BusinessFileProbe probe) =>
        Afd004Reader.LooksLikeAfd(probe.Prefix.Span)
        && string.Equals(
            Afd004Reader.DetectLayoutVersion(probe.Prefix.Span),
            "004",
            StringComparison.Ordinal);

    public async Task<BusinessFilePreview> BuildAsync(
        BusinessFilePreviewInput input,
        CancellationToken cancellationToken)
    {
        var document = await Afd004Reader.ReadAsync(input.Content, cancellationToken);
        var header = document.Header;
        var counts = Enumerable.Range(2, 6)
            .Select(value => (char)('0' + value))
            .ToDictionary(type => type, type => document.Records.Count(record => record.Type == type));

        var sections = new List<BusinessFilePreviewSection>
        {
            new("Identificação do arquivo", CompactFields(
                new("Documento", "Arquivo Fonte de Dados — AFD", true),
                new("Leiaute", header.LayoutVersion, true),
                new("Empregador", Display(header.EmployerName), true),
                new("CNPJ/CPF", Afd004Reader.MaskIdentifier(header.EmployerTaxId)),
                new("Período", $"{Afd004Reader.FormatDate(header.InitialDate)} a {Afd004Reader.FormatDate(header.FinalDate)}"),
                new("Geração", Afd004Reader.FormatDateTime(header.GeneratedAt)))),
            new("Origem declarada", CompactFields(
                new("Equipamento/registro", Afd004Reader.MaskIdentifier(header.DeviceOrRegistration), true),
                new("Fabricante/desenvolvedor", Afd004Reader.MaskIdentifier(header.DeveloperTaxId)),
                new("Modelo REP-C", Display(header.Model)),
                new("Assinatura", SignatureLabel(document)))),
            new("Resumo dos registros", CompactFields(
                new("Marcações REP-C/REP-A", Count(counts['3']), true),
                new("Marcações REP-P", Count(counts['7']), true),
                new("Alterações de empregados", Count(counts['5'])),
                new("Eventos sensíveis", Count(counts['6'])),
                new("Alterações do empregador", Count(counts['2'])),
                new("Ajustes de relógio", Count(counts['4'])))),
            new("Conferências técnicas", CompactFields(
                new("Ordem do NSR", Afd004Reader.HasStrictNsrOrder(document) ? "Compatível" : "Com divergência", true),
                new("Trailer", Afd004Reader.TrailerMatches(document) ? "Contagens compatíveis" : "Ausente ou divergente", true),
                new("Terminação das linhas", document.UsesCrLf ? "CRLF compatível" : "Diferente do leiaute"),
                new("CRC", CrcLabel(document)))),
        };

        var tables = new List<BusinessFilePreviewTable>();
        AddPunchesTable(tables, document);
        AddEmployeesTable(tables, document);
        AddEventsTable(tables, document);

        return new BusinessFilePreview(
            "AFD",
            "Arquivo Fonte de Dados",
            $"{Afd004Reader.FormatDate(header.InitialDate)} a {Afd004Reader.FormatDate(header.FinalDate)} · leiaute {header.LayoutVersion}",
            Name,
            Version,
            sections,
            tables,
            "Esta visualização organiza dados declarados no AFD original. Ela não substitui o arquivo oficial, o AEJ ou o espelho de ponto; não valida a assinatura CAdES, não altera marcações e não conclui a regularidade trabalhista.",
            "afd");
    }

    private static void AddPunchesTable(
        ICollection<BusinessFilePreviewTable> tables,
        Afd004Document document)
    {
        var punches = document.Records
            .Where(record => record.Type is '3' or '7')
            .Take(MaximumRows)
            .Select(record => (IReadOnlyList<string>)[
                record.Nsr.ToString(CultureInfo.InvariantCulture),
                Afd004Reader.FormatDateTime(record.OccurredAt),
                Afd004Reader.MaskIdentifier(record.EmployeeCpf),
                record.Type == '7' ? "REP-P" : "REP-C/REP-A",
                record.Detail ?? "Não informado",
                record.Type == '7' ? record.IsOffline == true ? "Off-line" : "On-line" : "—"])
            .ToArray();
        if (punches.Length > 0)
        {
            var total = document.Records.Count(record => record.Type is '3' or '7');
            tables.Add(new BusinessFilePreviewTable(
                "Marcações de ponto",
                ["NSR", "Data e hora", "CPF", "Origem", "Coletor", "Modo"],
                punches,
                total > MaximumRows
                    ? $"Exibindo as primeiras {MaximumRows} de {total} marcações. Baixe o original para conferência completa."
                    : null));
        }
    }

    private static void AddEmployeesTable(
        ICollection<BusinessFilePreviewTable> tables,
        Afd004Document document)
    {
        var rows = document.Records
            .Where(record => record.Type == '5')
            .Take(MaximumRows)
            .Select(record => (IReadOnlyList<string>)[
                record.Nsr.ToString(CultureInfo.InvariantCulture),
                Afd004Reader.FormatDateTime(record.OccurredAt),
                record.Detail ?? "Não informado",
                Display(record.EmployeeName),
                Afd004Reader.MaskIdentifier(record.EmployeeCpf)])
            .ToArray();
        if (rows.Length > 0)
        {
            tables.Add(new BusinessFilePreviewTable(
                "Movimentações de empregados",
                ["NSR", "Data e hora", "Operação", "Nome", "CPF"],
                rows));
        }
    }

    private static void AddEventsTable(
        ICollection<BusinessFilePreviewTable> tables,
        Afd004Document document)
    {
        var rows = document.Records
            .Where(record => record.Type is '2' or '4' or '6')
            .Take(MaximumRows)
            .Select(record => (IReadOnlyList<string>)[
                record.Nsr.ToString(CultureInfo.InvariantCulture),
                Afd004Reader.FormatDateTime(record.OccurredAt),
                record.Type switch { '2' => "Empregador", '4' => "Relógio", _ => "Evento sensível" },
                record.Detail ?? "Não informado"])
            .ToArray();
        if (rows.Length > 0)
        {
            tables.Add(new BusinessFilePreviewTable(
                "Eventos e ajustes declarados",
                ["NSR", "Data e hora", "Categoria", "Descrição"],
                rows));
        }
    }

    private static IReadOnlyList<BusinessFilePreviewField> CompactFields(
        params BusinessFilePreviewField[] fields) =>
        fields.Where(field => field.Value != "Não informado").ToArray();

    private static string Display(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "Não informado" : value.Trim();

    private static string Count(int value) => value.ToString("N0", CultureInfo.GetCultureInfo("pt-BR"));

    private static string SignatureLabel(Afd004Document document) =>
        document.DetachedSignatureDeclared
            ? "P7S destacado declarado — não validado"
            : document.SignaturePresent
                ? "Registro presente — não validado"
                : "Não localizada";

    private static string CrcLabel(Afd004Document document)
    {
        var values = document.Records
            .Where(record => record.CrcValid is not null)
            .Select(record => record.CrcValid!.Value)
            .Append(document.Header.CrcValid)
            .ToArray();
        return values.All(value => value)
            ? $"Compatível em {values.Length} registro(s)"
            : $"{values.Count(value => !value)} divergência(s)";
    }
}
