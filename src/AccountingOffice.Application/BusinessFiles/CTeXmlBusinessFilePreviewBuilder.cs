using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class CTeXmlBusinessFilePreviewBuilder : IBusinessFilePreviewBuilder
{
    private const int MaximumComponentRows = 100;

    public string Name => nameof(CTeXmlBusinessFilePreviewBuilder);
    public string Version => "1.0.0";
    public int Priority => 104;

    public bool CanBuild(BusinessFileProbe probe)
    {
        var prefix = Encoding.UTF8.GetString(probe.Prefix.Span)
            .TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        return prefix.Contains(CTeXmlBusinessFileHandler.NamespaceUri, StringComparison.Ordinal)
            && (ContainsRoot(prefix, "CTe") || ContainsRoot(prefix, "cteProc"));
    }

    public async Task<BusinessFilePreview> BuildAsync(
        BusinessFilePreviewInput input,
        CancellationToken cancellationToken)
    {
        if (input.Content.CanSeek)
        {
            input.Content.Position = 0;
        }

        using var reader = CTeXmlBusinessFileHandler.CreateReader(input.Content);
        var document = await XDocument.LoadAsync(reader, LoadOptions.SetLineInfo, cancellationToken);
        var root = document.Root ?? throw new XmlException("O XML não possui elemento raiz.");
        if (root.Name.NamespaceName != CTeXmlBusinessFileHandler.NamespaceUri
            || root.Name.LocalName is not ("CTe" or "cteProc"))
        {
            throw new XmlException("A raiz não corresponde a um CT-e.");
        }

        XNamespace ns = CTeXmlBusinessFileHandler.NamespaceUri;
        var infCte = root.Name.LocalName == "CTe"
            ? root.Element(ns + "infCte")
            : root.Descendants(ns + "infCte").FirstOrDefault();
        if (infCte is null)
        {
            throw new XmlException("O XML não contém o grupo infCte.");
        }

        var ide = infCte.Element(ns + "ide");
        var number = Display(Value(ide, ns + "nCT"));
        var series = Display(Value(ide, ns + "serie"));
        var issuedAt = CTeXmlBusinessFileHandler.FormatDateTime(Value(ide, ns + "dhEmi"));
        var accessKey = CTeXmlBusinessFileHandler.NormalizeAccessKey((string?)infCte.Attribute("Id"));

        var sections = new List<BusinessFilePreviewSection>
        {
            new(
                "Identificação",
                CompactFields(
                    new("Documento", "CT-e", true),
                    new("Modelo", ModelLabel(Value(ide, ns + "mod"))),
                    new("Número", number, true),
                    new("Série", series),
                    new("Emissão", issuedAt),
                    new("CFOP", Display(Value(ide, ns + "CFOP"))),
                    new("Natureza da operação", Display(Value(ide, ns + "natOp"))),
                    new("Tipo do serviço", ServiceTypeLabel(Value(ide, ns + "tpServ"))),
                    new("Modal", ModalLabel(Value(ide, ns + "modal"))),
                    new("Ambiente declarado", EnvironmentLabel(Value(ide, ns + "tpAmb"))),
                    new("Chave de acesso", CTeXmlBusinessFileHandler.MaskAccessKey(accessKey)))),
            new(
                "Percurso da prestação",
                CompactFields(
                    new("Início", CityAndState(ide, ns, "xMunIni", "UFIni"), true),
                    new("Término", CityAndState(ide, ns, "xMunFim", "UFFim"), true),
                    new("Município de envio", Display(Value(ide, ns + "xMunEnv"))),
                    new("Município de início", Display(Value(ide, ns + "xMunIni"))),
                    new("Município de término", Display(Value(ide, ns + "xMunFim"))))),
        };

        AddPartySection(sections, "Emitente", infCte.Element(ns + "emit"), ns, "enderEmit");
        AddPartySection(sections, "Remetente", infCte.Element(ns + "rem"), ns, "enderReme");
        AddPartySection(sections, "Expedidor", infCte.Element(ns + "exped"), ns, "enderExped");
        AddPartySection(sections, "Recebedor", infCte.Element(ns + "receb"), ns, "enderReceb");
        AddPartySection(sections, "Destinatário", infCte.Element(ns + "dest"), ns, "enderDest");

        var cargo = infCte.Element(ns + "infCTeNorm")?.Element(ns + "infCarga");
        if (cargo is not null)
        {
            sections.Add(new BusinessFilePreviewSection(
                "Carga declarada",
                CompactFields(
                    new("Produto predominante", Display(Value(cargo, ns + "proPred")), true),
                    new("Valor da carga", CTeXmlBusinessFileHandler.FormatMoney(Value(cargo, ns + "vCarga")), true),
                    new("Outras características", Display(Value(cargo, ns + "xOutCat"))))));
        }

        var values = infCte.Element(ns + "vPrest");
        if (values is not null)
        {
            sections.Add(new BusinessFilePreviewSection(
                "Valores da prestação",
                CompactFields(
                    new("Valor total", CTeXmlBusinessFileHandler.FormatMoney(Value(values, ns + "vTPrest")), true),
                    new("Valor a receber", CTeXmlBusinessFileHandler.FormatMoney(Value(values, ns + "vRec")), true))));
        }

        var tax = infCte.Element(ns + "imp");
        if (tax is not null)
        {
            var icms = tax.Element(ns + "ICMS")?.Elements().FirstOrDefault();
            sections.Add(new BusinessFilePreviewSection(
                "Tributação declarada",
                CompactFields(
                    new("Situação tributária", Display(Value(icms, ns + "CST"))),
                    new("Base de cálculo", CTeXmlBusinessFileHandler.FormatMoney(Value(icms, ns + "vBC"))),
                    new("Alíquota", FormatPercentage(Value(icms, ns + "pICMS"))),
                    new("ICMS", CTeXmlBusinessFileHandler.FormatMoney(Value(icms, ns + "vICMS"))),
                    new("Valor total dos tributos", CTeXmlBusinessFileHandler.FormatMoney(Value(tax, ns + "vTotTrib"))))));
        }

        var protocol = root.Descendants(ns + "infProt").FirstOrDefault();
        if (protocol is not null)
        {
            sections.Add(new BusinessFilePreviewSection(
                "Situação informada no arquivo",
                CompactFields(
                    new("Código", Display(Value(protocol, ns + "cStat"))),
                    new("Descrição", Display(Value(protocol, ns + "xMotivo")), true),
                    new("Protocolo", CTeXmlBusinessFileHandler.MaskIdentifier(Value(protocol, ns + "nProt"))),
                    new("Recebimento", CTeXmlBusinessFileHandler.FormatDateTime(Value(protocol, ns + "dhRecbto"))))));
        }

        var tables = new List<BusinessFilePreviewTable>();
        AddComponentsTable(tables, values, ns);
        AddQuantitiesTable(tables, cargo, ns);
        AddRelatedDocumentsTable(tables, infCte, ns);

        return new BusinessFilePreview(
            "CT-e",
            $"CT-e nº {number}",
            $"Série {series} · emissão {issuedAt}",
            Name,
            Version,
            sections,
            tables,
            "Esta é uma representação operacional dos dados declarados no XML. Ela não substitui o DACTE ou o documento fiscal oficial, não valida a assinatura, não consulta a SEFAZ, não recalcula tributos e não altera o arquivo original.",
            "cte");
    }

    private static void AddPartySection(
        ICollection<BusinessFilePreviewSection> sections,
        string title,
        XElement? party,
        XNamespace ns,
        string addressElement)
    {
        if (party is null)
        {
            return;
        }

        var address = party.Element(ns + addressElement);
        sections.Add(new BusinessFilePreviewSection(
            title,
            CompactFields(
                new("Nome", Display(Value(party, ns + "xNome")), true),
                new("CNPJ/CPF", CTeXmlBusinessFileHandler.MaskIdentifier(
                    Value(party, ns + "CNPJ") ?? Value(party, ns + "CPF"))),
                new("Inscrição estadual", CTeXmlBusinessFileHandler.MaskIdentifier(Value(party, ns + "IE"))),
                new("Endereço", Address(address, ns)),
                new("Município/UF", CityAndState(address, ns, "xMun", "UF"))))));
    }

    private static void AddComponentsTable(
        ICollection<BusinessFilePreviewTable> tables,
        XElement? values,
        XNamespace ns)
    {
        var components = values?.Elements(ns + "Comp").Take(MaximumComponentRows).ToArray() ?? [];
        if (components.Length == 0)
        {
            return;
        }

        tables.Add(new BusinessFilePreviewTable(
            "Componentes do valor da prestação",
            ["Componente", "Valor"],
            components.Select(component => (IReadOnlyList<string>)
                [Display(Value(component, ns + "xNome")), CTeXmlBusinessFileHandler.FormatMoney(Value(component, ns + "vComp"))])
                .ToArray()));
    }

    private static void AddQuantitiesTable(
        ICollection<BusinessFilePreviewTable> tables,
        XElement? cargo,
        XNamespace ns)
    {
        var quantities = cargo?.Elements(ns + "infQ").Take(MaximumComponentRows).ToArray() ?? [];
        if (quantities.Length == 0)
        {
            return;
        }

        tables.Add(new BusinessFilePreviewTable(
            "Quantidades da carga",
            ["Unidade", "Tipo de medida", "Quantidade"],
            quantities.Select(quantity => (IReadOnlyList<string>)
                [UnitLabel(Value(quantity, ns + "cUnid")), Display(Value(quantity, ns + "tpMed")), FormatQuantity(Value(quantity, ns + "qCarga"))])
                .ToArray()));
    }

    private static void AddRelatedDocumentsTable(
        ICollection<BusinessFilePreviewTable> tables,
        XElement infCte,
        XNamespace ns)
    {
        var documents = infCte.Descendants(ns + "chave")
            .Select(element => element.Value.Trim())
            .Where(value => value.Length > 0)
            .Take(MaximumComponentRows)
            .Select(value => (IReadOnlyList<string>)["Documento fiscal", CTeXmlBusinessFileHandler.MaskAccessKey(value)])
            .ToArray();
        if (documents.Length == 0)
        {
            return;
        }

        tables.Add(new BusinessFilePreviewTable(
            "Documentos fiscais relacionados",
            ["Tipo", "Chave mascarada"],
            documents));
    }

    private static IReadOnlyList<BusinessFilePreviewField> CompactFields(
        params BusinessFilePreviewField[] fields) =>
        fields.Where(field => field.Value != "Não informado").ToArray();

    private static string? Value(XElement? parent, XName name) =>
        CTeXmlBusinessFileHandler.Value(parent, name);

    private static string Display(string? value, int maximumLength = 180) =>
        CTeXmlBusinessFileHandler.Display(value, maximumLength);

    private static string Address(XElement? address, XNamespace ns)
    {
        var value = string.Join(", ", new[]
        {
            Value(address, ns + "xLgr"),
            Value(address, ns + "nro"),
            Value(address, ns + "xCpl"),
            Value(address, ns + "xBairro"),
        }.Where(item => !string.IsNullOrWhiteSpace(item)));
        return Display(value);
    }

    private static string CityAndState(XElement? parent, XNamespace ns, string city, string state)
    {
        var value = string.Join("/", new[] { Value(parent, ns + city), Value(parent, ns + state) }
            .Where(item => !string.IsNullOrWhiteSpace(item)));
        return Display(value);
    }

    private static string FormatQuantity(string? value) =>
        decimal.TryParse(value, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var amount)
            ? amount.ToString("0.####", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))
            : Display(value);

    private static string FormatPercentage(string? value) =>
        decimal.TryParse(value, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var amount)
            ? $"{amount.ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))}%"
            : Display(value);

    private static string ModelLabel(string? value) => value == "57" ? "57 — CT-e" : Display(value);
    private static string ServiceTypeLabel(string? value) => value switch
    {
        "0" => "Normal",
        "1" => "Subcontratação",
        "2" => "Redespacho",
        "3" => "Redespacho intermediário",
        "4" => "Serviço vinculado a multimodal",
        _ => Display(value),
    };
    private static string ModalLabel(string? value) => value switch
    {
        "01" => "Rodoviário",
        "02" => "Aéreo",
        "03" => "Aquaviário",
        "04" => "Ferroviário",
        "05" => "Dutoviário",
        "06" => "Multimodal",
        _ => Display(value),
    };
    private static string EnvironmentLabel(string? value) => value switch
    {
        "1" => "Produção",
        "2" => "Homologação",
        _ => Display(value),
    };
    private static string UnitLabel(string? value) => value switch
    {
        "00" => "M³",
        "01" => "KG",
        "02" => "TON",
        "03" => "UN",
        "04" => "LITROS",
        "05" => "MMBTU",
        _ => Display(value),
    };
    private static bool ContainsRoot(string prefix, string localName) =>
        prefix.Contains($"<{localName}", StringComparison.Ordinal)
        || prefix.Contains($":{localName}", StringComparison.Ordinal);
}
