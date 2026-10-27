using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class NFeXmlBusinessFilePreviewBuilder : IBusinessFilePreviewBuilder
{
    private const string NamespaceUri = "http://www.portalfiscal.inf.br/nfe";
    private const long MaximumXmlCharacters = 5_000_000;
    private const int MaximumProductRows = 200;
    private static readonly CultureInfo PortugueseBrazil = CultureInfo.GetCultureInfo("pt-BR");

    public string Name => nameof(NFeXmlBusinessFilePreviewBuilder);
    public string Version => "1.0.0";
    public int Priority => 100;

    public bool CanBuild(BusinessFileProbe probe)
    {
        var prefix = Encoding.UTF8.GetString(probe.Prefix.Span)
            .TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        return prefix.Contains(NamespaceUri, StringComparison.Ordinal)
            && (ContainsRoot(prefix, "NFe") || ContainsRoot(prefix, "nfeProc"));
    }

    public async Task<BusinessFilePreview> BuildAsync(
        BusinessFilePreviewInput input,
        CancellationToken cancellationToken)
    {
        if (input.Content.CanSeek)
        {
            input.Content.Position = 0;
        }

        using var reader = CreateReader(input.Content);
        var document = await XDocument.LoadAsync(
            reader,
            LoadOptions.SetLineInfo,
            cancellationToken);
        var root = document.Root
            ?? throw new XmlException("O XML não possui elemento raiz.");
        if (root.Name.NamespaceName != NamespaceUri
            || root.Name.LocalName is not ("NFe" or "nfeProc"))
        {
            throw new XmlException("A raiz não corresponde a uma NF-e ou NFC-e.");
        }

        XNamespace ns = NamespaceUri;
        var infNFe = root.Name.LocalName == "NFe"
            ? root.Element(ns + "infNFe")
            : root.Descendants(ns + "infNFe").FirstOrDefault();
        if (infNFe is null)
        {
            throw new XmlException("O XML não contém o grupo infNFe.");
        }

        var ide = infNFe.Element(ns + "ide");
        var model = Value(ide, ns + "mod");
        var documentType = model == "65" ? "NFC-e" : "NF-e";
        var number = Value(ide, ns + "nNF") ?? "não informado";
        var series = Value(ide, ns + "serie") ?? "não informada";
        var issuedAt = FormatIssuedAt(Value(ide, ns + "dhEmi") ?? Value(ide, ns + "dEmi"));
        var accessKey = NormalizeAccessKey((string?)infNFe.Attribute("Id"));
        var protocol = root.Descendants(ns + "nProt")
            .Select(element => element.Value.Trim())
            .FirstOrDefault(value => value.Length > 0);
        var protocolStatus = root.Descendants(ns + "infProt").FirstOrDefault();

        var sections = new List<BusinessFilePreviewSection>
        {
            new(
                "Identificação",
                CompactFields(
                    new("Tipo", documentType, true),
                    new("Número", number, true),
                    new("Série", series),
                    new("Emissão", issuedAt),
                    new("Natureza da operação", Display(Value(ide, ns + "natOp"))),
                    new("Chave de acesso", MaskAccessKey(accessKey)),
                    new("Ambiente declarado", EnvironmentLabel(Value(ide, ns + "tpAmb"))),
                    new("Finalidade", PurposeLabel(Value(ide, ns + "finNFe"))))),
        };

        AddPartySection(sections, "Emitente", infNFe.Element(ns + "emit"), ns, "enderEmit");
        AddPartySection(sections, "Destinatário", infNFe.Element(ns + "dest"), ns, "enderDest");

        var total = infNFe.Element(ns + "total")?.Element(ns + "ICMSTot");
        if (total is not null)
        {
            sections.Add(
                new BusinessFilePreviewSection(
                    "Totais declarados",
                    CompactFields(
                        new("Produtos", FormatMoney(Value(total, ns + "vProd"))),
                        new("Base de ICMS", FormatMoney(Value(total, ns + "vBC"))),
                        new("ICMS", FormatMoney(Value(total, ns + "vICMS"))),
                        new("Desconto", FormatMoney(Value(total, ns + "vDesc"))),
                        new("Frete", FormatMoney(Value(total, ns + "vFrete"))),
                        new("Total do documento", FormatMoney(Value(total, ns + "vNF")), true))));
        }

        if (protocolStatus is not null)
        {
            sections.Add(
                new BusinessFilePreviewSection(
                    "Situação informada no arquivo",
                    CompactFields(
                        new("Código", Display(Value(protocolStatus, ns + "cStat"))),
                        new("Descrição", Display(Value(protocolStatus, ns + "xMotivo"))),
                        new("Protocolo", MaskIdentifier(protocol)),
                        new("Recebimento", FormatIssuedAt(
                            Value(protocolStatus, ns + "dhRecbto"))))));
        }

        var transport = infNFe.Element(ns + "transp");
        if (transport is not null)
        {
            sections.Add(
                new BusinessFilePreviewSection(
                    "Transporte",
                    [new("Modalidade do frete", FreightLabel(Value(transport, ns + "modFrete")))]));
        }

        var additionalInformation = Display(
            Value(infNFe.Element(ns + "infAdic"), ns + "infCpl"),
            maximumLength: 500);
        if (additionalInformation != "Não informado")
        {
            sections.Add(
                new BusinessFilePreviewSection(
                    "Informações adicionais",
                    [new("Observação declarada", additionalInformation)]));
        }

        var tables = new List<BusinessFilePreviewTable>();
        AddProductsTable(tables, infNFe, ns);
        AddPaymentsTable(tables, infNFe, ns);

        return new BusinessFilePreview(
            documentType,
            $"{documentType} nº {number}",
            $"Série {series} · emissão {issuedAt}",
            Name,
            Version,
            sections,
            tables,
            "Esta é uma visualização operacional dos dados declarados no XML. Ela não substitui o documento fiscal, não valida autorização na SEFAZ e não altera o arquivo original.",
            documentType == "NF-e" ? "nfe" : "nfce");
    }

    private static void AddProductsTable(
        ICollection<BusinessFilePreviewTable> tables,
        XElement infNFe,
        XNamespace ns)
    {
        var products = infNFe.Elements(ns + "det")
            .Select(detail => new
            {
                Number = (string?)detail.Attribute("nItem"),
                Product = detail.Element(ns + "prod"),
            })
            .Where(item => item.Product is not null)
            .ToArray();
        if (products.Length == 0)
        {
            return;
        }

        var rows = products
            .Take(MaximumProductRows)
            .Select(item => (IReadOnlyList<string>)
            [
                Display(item.Number),
                Display(Value(item.Product, ns + "cProd")),
                Display(Value(item.Product, ns + "xProd")),
                Display(Value(item.Product, ns + "NCM")),
                Display(Value(item.Product, ns + "CFOP")),
                FormatQuantity(Value(item.Product, ns + "qCom")),
                Display(Value(item.Product, ns + "uCom")),
                FormatMoney(Value(item.Product, ns + "vUnCom")),
                FormatMoney(Value(item.Product, ns + "vProd")),
            ])
            .ToArray();
        var note = products.Length > MaximumProductRows
            ? $"Exibindo os primeiros {MaximumProductRows} de {products.Length} itens. O XML original permanece disponível para download."
            : $"{products.Length} item(ns) declarado(s) no arquivo.";

        tables.Add(
            new BusinessFilePreviewTable(
                "Produtos e serviços",
                ["Item", "Código", "Descrição", "NCM", "CFOP", "Quantidade", "Unidade", "Valor unitário", "Total"],
                rows,
                note));
    }

    private static void AddPaymentsTable(
        ICollection<BusinessFilePreviewTable> tables,
        XElement infNFe,
        XNamespace ns)
    {
        var payments = infNFe.Element(ns + "pag")?
            .Elements(ns + "detPag")
            .ToArray() ?? [];
        if (payments.Length == 0)
        {
            return;
        }

        tables.Add(
            new BusinessFilePreviewTable(
                "Pagamento declarado",
                ["Forma", "Valor"],
                payments
                    .Select(payment => (IReadOnlyList<string>)
                    [
                        PaymentLabel(Value(payment, ns + "tPag")),
                        FormatMoney(Value(payment, ns + "vPag")),
                    ])
                    .ToArray()));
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
        var city = Value(address, ns + "xMun");
        var state = Value(address, ns + "UF");
        var cityAndState = string.Join(
            "/",
            new[] { city, state }.Where(value => !string.IsNullOrWhiteSpace(value)));
        var street = string.Join(
            ", ",
            new[] { Value(address, ns + "xLgr"), Value(address, ns + "nro") }
                .Where(value => !string.IsNullOrWhiteSpace(value)));

        sections.Add(
            new BusinessFilePreviewSection(
                title,
                CompactFields(
                    new("Nome", Display(Value(party, ns + "xNome")), true),
                    new("CNPJ/CPF", MaskIdentifier(
                        Value(party, ns + "CNPJ") ?? Value(party, ns + "CPF"))),
                    new("Inscrição estadual", MaskIdentifier(Value(party, ns + "IE"))),
                    new("Endereço", Display(street)),
                    new("Bairro", Display(Value(address, ns + "xBairro"))),
                    new("Município/UF", Display(cityAndState)))));
    }

    private static IReadOnlyList<BusinessFilePreviewField> CompactFields(
        params BusinessFilePreviewField[] fields) =>
        fields.Where(field => field.Value != "Não informado").ToArray();

    private static string? Value(XElement? parent, XName name)
    {
        var value = parent?.Element(name)?.Value.Trim();
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static string Display(string? value, int maximumLength = 180)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "Não informado";
        }

        var normalized = string.Join(' ', value.Split(
            [' ', '\t', '\r', '\n'],
            StringSplitOptions.RemoveEmptyEntries));
        return normalized.Length <= maximumLength
            ? normalized
            : $"{normalized[..maximumLength]}…";
    }

    private static string FormatIssuedAt(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "Não informado";
        }

        if (DateOnly.TryParseExact(
                value,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var date))
        {
            return date.ToString("dd/MM/yyyy", PortugueseBrazil);
        }

        return DateTimeOffset.TryParse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces,
                out var issuedAt)
            ? issuedAt.ToString("dd/MM/yyyy 'às' HH:mm", PortugueseBrazil)
            : Display(value);
    }

    private static string FormatMoney(string? value) =>
        decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount)
            ? $"R$ {amount.ToString("N2", PortugueseBrazil)}"
            : Display(value);

    private static string FormatQuantity(string? value) =>
        decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount)
            ? amount.ToString("0.####", PortugueseBrazil)
            : Display(value);

    private static string? NormalizeAccessKey(string? value)
    {
        var normalized = value?.Trim();
        return normalized?.StartsWith("NFe", StringComparison.Ordinal) == true
            ? normalized[3..]
            : normalized;
    }

    private static string MaskAccessKey(string? value) =>
        value is { Length: 44 } && value.All(char.IsDigit)
            ? $"{value[..4]}…{value[^8..]}"
            : "Não informado";

    private static string MaskIdentifier(string? value)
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

    private static string EnvironmentLabel(string? value) => value switch
    {
        "1" => "Produção",
        "2" => "Homologação",
        _ => Display(value),
    };

    private static string PurposeLabel(string? value) => value switch
    {
        "1" => "Normal",
        "2" => "Complementar",
        "3" => "Ajuste",
        "4" => "Devolução de mercadoria",
        _ => Display(value),
    };

    private static string FreightLabel(string? value) => value switch
    {
        "0" => "Contratação por conta do remetente",
        "1" => "Contratação por conta do destinatário",
        "2" => "Contratação por conta de terceiros",
        "3" => "Transporte próprio do remetente",
        "4" => "Transporte próprio do destinatário",
        "9" => "Sem ocorrência de transporte",
        _ => Display(value),
    };

    private static string PaymentLabel(string? value) => value switch
    {
        "01" => "Dinheiro",
        "02" => "Cheque",
        "03" => "Cartão de crédito",
        "04" => "Cartão de débito",
        "15" => "Boleto bancário",
        "16" => "Depósito bancário",
        "17" => "Pagamento instantâneo (PIX)",
        "18" => "Transferência bancária",
        "90" => "Sem pagamento",
        "99" => "Outros",
        _ => string.IsNullOrWhiteSpace(value) ? "Não informado" : $"Código {Display(value)}",
    };

    private static bool ContainsRoot(string prefix, string localName) =>
        prefix.Contains($"<{localName}", StringComparison.Ordinal)
        || prefix.Contains($":{localName}", StringComparison.Ordinal);

    private static XmlReader CreateReader(Stream content) =>
        XmlReader.Create(
            content,
            new XmlReaderSettings
            {
                Async = true,
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = MaximumXmlCharacters,
                IgnoreComments = true,
            });
}

