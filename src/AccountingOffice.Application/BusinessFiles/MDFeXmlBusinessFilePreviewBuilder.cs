using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class MDFeXmlBusinessFilePreviewBuilder : IBusinessFilePreviewBuilder
{
    private const int MaximumRows = 200;

    public string Name => nameof(MDFeXmlBusinessFilePreviewBuilder);
    public string Version => "1.0.0";
    public int Priority => 103;

    public bool CanBuild(BusinessFileProbe probe)
    {
        var prefix = Encoding.UTF8.GetString(probe.Prefix.Span)
            .TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        return prefix.Contains(MDFeXmlBusinessFileHandler.NamespaceUri, StringComparison.Ordinal)
            && (ContainsRoot(prefix, "MDFe") || ContainsRoot(prefix, "mdfeProc"));
    }

    public async Task<BusinessFilePreview> BuildAsync(
        BusinessFilePreviewInput input,
        CancellationToken cancellationToken)
    {
        if (input.Content.CanSeek) input.Content.Position = 0;

        using var reader = MDFeXmlBusinessFileHandler.CreateReader(input.Content);
        var document = await XDocument.LoadAsync(reader, LoadOptions.SetLineInfo, cancellationToken);
        var root = document.Root ?? throw new XmlException("O XML não possui elemento raiz.");
        if (root.Name.NamespaceName != MDFeXmlBusinessFileHandler.NamespaceUri
            || root.Name.LocalName is not ("MDFe" or "mdfeProc"))
        {
            throw new XmlException("A raiz não corresponde a um MDF-e.");
        }

        XNamespace ns = MDFeXmlBusinessFileHandler.NamespaceUri;
        var infMDFe = root.Name.LocalName == "MDFe"
            ? root.Element(ns + "infMDFe")
            : root.Descendants(ns + "infMDFe").FirstOrDefault();
        if (infMDFe is null) throw new XmlException("O XML não contém o grupo infMDFe.");

        var ide = infMDFe.Element(ns + "ide");
        var number = Display(Value(ide, ns + "nMDF"));
        var series = Display(Value(ide, ns + "serie"));
        var issuedAt = MDFeXmlBusinessFileHandler.FormatDateTime(Value(ide, ns + "dhEmi"));
        var accessKey = MDFeXmlBusinessFileHandler.NormalizeAccessKey((string?)infMDFe.Attribute("Id"));

        var sections = new List<BusinessFilePreviewSection>
        {
            new("Identificação", CompactFields(
                new("Documento", "MDF-e", true),
                new("Modelo", Value(ide, ns + "mod") == "58" ? "58 — MDF-e" : Display(Value(ide, ns + "mod"))),
                new("Número", number, true),
                new("Série", series),
                new("Emissão", issuedAt),
                new("Início previsto da viagem", MDFeXmlBusinessFileHandler.FormatDateTime(Value(ide, ns + "dhIniViagem"))),
                new("Modal", ModalLabel(Value(ide, ns + "modal"))),
                new("Tipo do emitente", IssuerTypeLabel(Value(ide, ns + "tpEmit"))),
                new("Ambiente declarado", EnvironmentLabel(Value(ide, ns + "tpAmb"))),
                new("Chave de acesso", MDFeXmlBusinessFileHandler.MaskAccessKey(accessKey)))),
            new("Percurso declarado", CompactFields(
                new("UF de carregamento", Display(Value(ide, ns + "UFIni")), true),
                new("UF de descarregamento", Display(Value(ide, ns + "UFFim")), true),
                new("Municípios de carregamento", JoinValues(ide?.Elements(ns + "infMunCarrega"), ns + "xMunCarrega")),
                new("UFs do percurso", JoinValues(ide?.Elements(ns + "infPercurso"), ns + "UFPer")))),
        };

        AddIssuerSection(sections, infMDFe.Element(ns + "emit"), ns);
        AddTotalsSection(sections, infMDFe.Element(ns + "tot"), ns);
        AddVehicleSection(sections, infMDFe, ns);

        var protocol = root.Descendants(ns + "infProt").FirstOrDefault();
        if (protocol is not null)
        {
            sections.Add(new BusinessFilePreviewSection(
                "Situação informada no arquivo",
                CompactFields(
                    new("Código", Display(Value(protocol, ns + "cStat"))),
                    new("Descrição", Display(Value(protocol, ns + "xMotivo")), true),
                    new("Protocolo", MDFeXmlBusinessFileHandler.MaskIdentifier(Value(protocol, ns + "nProt"))),
                    new("Recebimento", MDFeXmlBusinessFileHandler.FormatDateTime(Value(protocol, ns + "dhRecbto"))))));
        }

        var tables = new List<BusinessFilePreviewTable>();
        AddUnloadTable(tables, infMDFe, ns);
        AddRelatedDocumentsTable(tables, infMDFe, ns);
        AddDriversTable(tables, infMDFe, ns);

        return new BusinessFilePreview(
            "MDF-e",
            $"MDF-e nº {number}",
            $"Série {series} · emissão {issuedAt}",
            Name,
            Version,
            sections,
            tables,
            "Esta é uma representação operacional dos dados declarados no XML. Ela não substitui o DAMDFE ou o documento fiscal oficial, não valida a assinatura, não consulta a SEFAZ, não encerra o manifesto e não altera o arquivo original.",
            "mdfe");
    }

    private static void AddIssuerSection(
        ICollection<BusinessFilePreviewSection> sections,
        XElement? issuer,
        XNamespace ns)
    {
        if (issuer is null) return;
        var address = issuer.Element(ns + "enderEmit");
        sections.Add(new BusinessFilePreviewSection(
            "Emitente",
            CompactFields(
                new("Nome", Display(Value(issuer, ns + "xNome")), true),
                new("CNPJ/CPF", MDFeXmlBusinessFileHandler.MaskIdentifier(Value(issuer, ns + "CNPJ") ?? Value(issuer, ns + "CPF"))),
                new("Inscrição estadual", MDFeXmlBusinessFileHandler.MaskIdentifier(Value(issuer, ns + "IE"))),
                new("Município/UF", CityAndState(address, ns)))));
    }

    private static void AddTotalsSection(
        ICollection<BusinessFilePreviewSection> sections,
        XElement? totals,
        XNamespace ns)
    {
        if (totals is null) return;
        sections.Add(new BusinessFilePreviewSection(
            "Totais declarados",
            CompactFields(
                new("CT-e vinculados", Display(Value(totals, ns + "qCTe"))),
                new("NF-e vinculadas", Display(Value(totals, ns + "qNFe"))),
                new("MDF-e vinculados", Display(Value(totals, ns + "qMDFe"))),
                new("Valor da carga", MDFeXmlBusinessFileHandler.FormatMoney(Value(totals, ns + "vCarga")), true),
                new("Peso bruto", $"{MDFeXmlBusinessFileHandler.FormatQuantity(Value(totals, ns + "qCarga"))} {UnitLabel(Value(totals, ns + "cUnid"))}", true))));
    }

    private static void AddVehicleSection(
        ICollection<BusinessFilePreviewSection> sections,
        XElement infMDFe,
        XNamespace ns)
    {
        var vehicle = infMDFe.Descendants(ns + "veicTracao").FirstOrDefault();
        if (vehicle is null) return;
        var rntrc = infMDFe.Descendants(ns + "RNTRC")
            .Select(element => element.Value.Trim())
            .FirstOrDefault(value => value.Length > 0);
        sections.Add(new BusinessFilePreviewSection(
            "Veículo de tração",
            CompactFields(
                new("Placa", MDFeXmlBusinessFileHandler.MaskIdentifier(Value(vehicle, ns + "placa")), true),
                new("RNTRC", MDFeXmlBusinessFileHandler.MaskIdentifier(rntrc)),
                new("Tara", MDFeXmlBusinessFileHandler.FormatQuantity(Value(vehicle, ns + "tara"))),
                new("Capacidade", MDFeXmlBusinessFileHandler.FormatQuantity(Value(vehicle, ns + "capKG"))),
                new("UF", Display(Value(vehicle, ns + "UF"))))));
    }

    private static void AddUnloadTable(
        ICollection<BusinessFilePreviewTable> tables,
        XElement infMDFe,
        XNamespace ns)
    {
        var rows = infMDFe.Descendants(ns + "infMunDescarga")
            .Take(MaximumRows)
            .Select(city => (IReadOnlyList<string>)[
                Display(Value(city, ns + "xMunDescarga")),
                Display(Value(city, ns + "cMunDescarga")),
                city.Elements(ns + "infCTe").Count().ToString(),
                city.Elements(ns + "infNFe").Count().ToString(),
                city.Elements(ns + "infMDFeTransp").Count().ToString()])
            .ToArray();
        if (rows.Length > 0)
        {
            tables.Add(new BusinessFilePreviewTable(
                "Municípios de descarregamento",
                ["Município", "Código", "CT-e", "NF-e", "MDF-e"],
                rows));
        }
    }

    private static void AddRelatedDocumentsTable(
        ICollection<BusinessFilePreviewTable> tables,
        XElement infMDFe,
        XNamespace ns)
    {
        var rows = new List<IReadOnlyList<string>>();
        AddKeys(rows, infMDFe.Descendants(ns + "chCTe"), "CT-e");
        AddKeys(rows, infMDFe.Descendants(ns + "chNFe"), "NF-e");
        AddKeys(rows, infMDFe.Descendants(ns + "chMDFe"), "MDF-e");
        if (rows.Count > 0)
        {
            tables.Add(new BusinessFilePreviewTable(
                "Documentos fiscais relacionados",
                ["Tipo", "Chave mascarada"],
                rows.Take(MaximumRows).ToArray()));
        }
    }

    private static void AddKeys(List<IReadOnlyList<string>> rows, IEnumerable<XElement> elements, string type)
    {
        foreach (var key in elements.Select(element => element.Value.Trim()).Where(value => value.Length > 0))
        {
            rows.Add([type, MDFeXmlBusinessFileHandler.MaskAccessKey(key)]);
        }
    }

    private static void AddDriversTable(
        ICollection<BusinessFilePreviewTable> tables,
        XElement infMDFe,
        XNamespace ns)
    {
        var rows = infMDFe.Descendants(ns + "condutor")
            .Take(MaximumRows)
            .Select(driver => (IReadOnlyList<string>)[
                Display(Value(driver, ns + "xNome")),
                MDFeXmlBusinessFileHandler.MaskIdentifier(Value(driver, ns + "CPF"))])
            .ToArray();
        if (rows.Length > 0)
        {
            tables.Add(new BusinessFilePreviewTable("Condutores declarados", ["Nome", "CPF"], rows));
        }
    }

    private static IReadOnlyList<BusinessFilePreviewField> CompactFields(params BusinessFilePreviewField[] fields) =>
        fields.Where(field => field.Value != "Não informado").ToArray();
    private static string? Value(XElement? parent, XName name) => MDFeXmlBusinessFileHandler.Value(parent, name);
    private static string Display(string? value) => MDFeXmlBusinessFileHandler.Display(value);
    private static string CityAndState(XElement? address, XNamespace ns)
    {
        var value = string.Join("/", new[] { Value(address, ns + "xMun"), Value(address, ns + "UF") }
            .Where(item => !string.IsNullOrWhiteSpace(item)));
        return Display(value);
    }
    private static string JoinValues(IEnumerable<XElement>? parents, XName child)
    {
        var values = parents?.Select(parent => Value(parent, child)).Where(value => !string.IsNullOrWhiteSpace(value)).ToArray() ?? [];
        return values.Length == 0 ? "Não informado" : string.Join(" · ", values!);
    }
    private static string ModalLabel(string? value) => value switch
    {
        "1" => "Rodoviário", "2" => "Aéreo", "3" => "Aquaviário", "4" => "Ferroviário", _ => Display(value),
    };
    private static string IssuerTypeLabel(string? value) => value switch
    {
        "1" => "Prestador de serviço de transporte", "2" => "Transportador de carga própria", "3" => "Prestador com CT-e globalizado", _ => Display(value),
    };
    private static string EnvironmentLabel(string? value) => value switch
    {
        "1" => "Produção", "2" => "Homologação", _ => Display(value),
    };
    private static string UnitLabel(string? value) => value switch
    {
        "01" => "kg", "02" => "t", _ => Display(value),
    };
    private static bool ContainsRoot(string prefix, string localName) =>
        prefix.Contains($"<{localName}", StringComparison.Ordinal)
        || prefix.Contains($":{localName}", StringComparison.Ordinal);
}
