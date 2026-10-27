using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using AccountingOffice.Domain.BusinessFiles;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class NFeXmlBusinessFileHandler : IBusinessFileHandler
{
    private const string NamespaceUri = "http://www.portalfiscal.inf.br/nfe";
    private const long MaximumXmlCharacters = 5_000_000;
    private readonly BusinessFileSchemaCatalog _schemaCatalog;

    public NFeXmlBusinessFileHandler()
        : this(BusinessFileSchemaCatalog.Default)
    {
    }

    public NFeXmlBusinessFileHandler(BusinessFileSchemaCatalog schemaCatalog)
    {
        _schemaCatalog = schemaCatalog;
    }

    public string Name => nameof(NFeXmlBusinessFileHandler);
    public string Version => "1.3.0";
    public int Priority => 100;

    public bool CanHandle(BusinessFileProbe probe)
    {
        var prefix = Encoding.UTF8.GetString(probe.Prefix.Span)
            .TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        if (!prefix.Contains(NamespaceUri, StringComparison.Ordinal))
        {
            return false;
        }

        return ContainsRoot(prefix, "NFe") || ContainsRoot(prefix, "nfeProc");
    }

    public async Task<BusinessFileDetection> DetectAsync(
        BusinessFileProbe probe,
        CancellationToken cancellationToken)
    {
        await using var content = new MemoryStream(probe.Prefix.ToArray());
        using var reader = CreateReader(content);
        string? rootName = null;
        string? version = null;
        string? model = null;

        while (await reader.ReadAsync())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (reader.NodeType != XmlNodeType.Element
                || reader.NamespaceURI != NamespaceUri)
            {
                continue;
            }

            if (rootName is null)
            {
                if (reader.LocalName is not ("NFe" or "nfeProc"))
                {
                    throw new XmlException("A raiz não corresponde a uma NF-e ou NFC-e.");
                }

                rootName = reader.LocalName;
                version = reader.GetAttribute("versao");
            }

            if (reader.LocalName == "infNFe")
            {
                version = reader.GetAttribute("versao") ?? version;
            }

            if (reader.LocalName == "mod")
            {
                model = (await reader.ReadElementContentAsStringAsync()).Trim();
                break;
            }
        }

        if (rootName is null)
        {
            throw new XmlException("O XML não possui uma raiz NF-e reconhecida.");
        }

        var format = FormatFromModel(model);
        return new BusinessFileDetection(
            format,
            string.IsNullOrWhiteSpace(version) ? "não informada" : version,
            model is "55" or "65" ? 0.99m : 0.95m,
            $"Namespace oficial, raiz {rootName} e modelo {model ?? "não localizado"} reconhecidos.");
    }

    public async Task<BusinessFileAnalysisResult> AnalyzeAsync(
        BusinessFileAnalysisInput input,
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
            return new BusinessFileAnalysisResult(
                [
                    new BusinessFileFindingData(
                        "NFE_INFO_MISSING",
                        BusinessFileFindingSeverity.Error,
                        "O XML possui namespace de NF-e, mas não contém o grupo infNFe.",
                        $"/{root.Name.LocalName}",
                        "Confirme se o arquivo exportado pelo sistema emissor está completo."),
                ]);
        }

        var findings = new List<BusinessFileFindingData>();
        var references = new List<BusinessFileReferenceData>();
        var version = (string?)infNFe.Attribute("versao")
            ?? input.Detection.LayoutVersion;
        var ide = infNFe.Element(ns + "ide");
        var model = Value(ide, ns + "mod");
        var number = Value(ide, ns + "nNF");
        var series = Value(ide, ns + "serie");
        var issuedAt = Value(ide, ns + "dhEmi") ?? Value(ide, ns + "dEmi");

        findings.Add(
            new BusinessFileFindingData(
                "NFE_DOCUMENT_IDENTIFIED",
                BusinessFileFindingSeverity.Information,
                $"{FormatFromModel(model)} identificada: número {number ?? "não informado"}, série {series ?? "não informada"}, emissão {FormatIssuedAt(issuedAt)}.",
                $"/{root.Name.LocalName}/NFe/infNFe/ide"));

        if (!_schemaCatalog.TryGetActive(
                BusinessFileSchemaCatalog.NFeDocumentType,
                version,
                out var schemaPackage))
        {
            var supportedLayouts = string.Join(
                ", ",
                _schemaCatalog.GetActiveLayoutVersions(
                    BusinessFileSchemaCatalog.NFeDocumentType));
            findings.Add(
                new BusinessFileFindingData(
                    "NFE_LAYOUT_UNSUPPORTED",
                    BusinessFileFindingSeverity.Error,
                    $"O leiaute {version} foi reconhecido, mas os pacotes ativos suportam: {supportedLayouts}.",
                    $"/{root.Name.LocalName}/NFe/infNFe/@versao",
                    $"Exporte o documento em um leiaute suportado ({supportedLayouts}) ou aguarde um adaptador compatível."));
        }
        else
        {
            var nfe = root.Name.LocalName == "NFe"
                ? root
                : root.Element(ns + "NFe");
            if (nfe is not null)
            {
                var schemaValidator = BusinessFileXmlSchemaValidator.ForPackage(schemaPackage);
                AddSchemaFindings(
                    findings,
                    schemaValidator.Validate(nfe),
                    schemaValidator.SchemaVersion,
                    schemaValidator.PackageVersion,
                    $"/{root.Name.LocalName}/NFe");
            }
        }

        if (model is not ("55" or "65"))
        {
            findings.Add(
                new BusinessFileFindingData(
                    "NFE_MODEL_UNKNOWN",
                    BusinessFileFindingSeverity.Warning,
                    $"O modelo {model ?? "não informado"} não corresponde a NF-e 55 ou NFC-e 65.",
                    $"/{root.Name.LocalName}/NFe/infNFe/ide/mod"));
        }

        var accessKey = ((string?)infNFe.Attribute("Id"))?.Trim();
        if (accessKey?.StartsWith("NFe", StringComparison.Ordinal) == true)
        {
            accessKey = accessKey[3..];
        }

        if (accessKey is not null
            && accessKey.Length == 44
            && accessKey.All(char.IsDigit))
        {
            references.Add(
                BusinessFileReferenceHasher.Create(
                    BusinessFileReferenceHasher.NFeAccessKeyScheme,
                    accessKey,
                    BusinessFileReferenceRole.PrimaryDocument));
            findings.Add(
                new BusinessFileFindingData(
                    "NFE_ACCESS_KEY_IDENTIFIED",
                    BusinessFileFindingSeverity.Information,
                    $"Chave de acesso identificada: {MaskAccessKey(accessKey)}.",
                    $"/{root.Name.LocalName}/NFe/infNFe/@Id"));
        }
        else
        {
            findings.Add(
                new BusinessFileFindingData(
                    "NFE_ACCESS_KEY_INVALID",
                    BusinessFileFindingSeverity.Warning,
                    "A chave de acesso não foi encontrada no formato esperado de 44 dígitos.",
                    $"/{root.Name.LocalName}/NFe/infNFe/@Id",
                    "Confirme a integridade do XML exportado pelo emissor."));
        }

        AddPartyFinding(
            findings,
            infNFe.Element(ns + "emit"),
            ns,
            "NFE_ISSUER_IDENTIFIED",
            "Emitente",
            $"/{root.Name.LocalName}/NFe/infNFe/emit");
        AddPartyFinding(
            findings,
            infNFe.Element(ns + "dest"),
            ns,
            "NFE_RECIPIENT_IDENTIFIED",
            "Destinatário",
            $"/{root.Name.LocalName}/NFe/infNFe/dest");

        var total = infNFe
            .Element(ns + "total")?
            .Element(ns + "ICMSTot");
        var productTotal = DecimalValue(total, ns + "vProd");
        var invoiceTotal = DecimalValue(total, ns + "vNF");
        if (productTotal is not null || invoiceTotal is not null)
        {
            findings.Add(
                new BusinessFileFindingData(
                    "NFE_TOTALS_IDENTIFIED",
                    BusinessFileFindingSeverity.Information,
                    $"Totais declarados: produtos {FormatMoney(productTotal)}; documento {FormatMoney(invoiceTotal)}.",
                    $"/{root.Name.LocalName}/NFe/infNFe/total/ICMSTot"));
        }

        var protocol = root
            .Descendants(ns + "nProt")
            .Select(element => element.Value.Trim())
            .FirstOrDefault(value => value.Length > 0);
        if (protocol is not null)
        {
            findings.Add(
                new BusinessFileFindingData(
                    "NFE_PROTOCOL_IDENTIFIED",
                    BusinessFileFindingSeverity.Information,
                    $"Protocolo presente: {MaskIdentifier(protocol)}.",
                    $"/{root.Name.LocalName}/protNFe/infProt/nProt"));
        }

        findings.Add(
            new BusinessFileFindingData(
                "NFE_STRUCTURAL_INSPECTION_COMPLETED",
                BusinessFileFindingSeverity.Information,
                "Inspeção estrutural concluída. A compatibilidade XSD é informada separadamente; o resultado não verifica assinatura digital nem consulta à SEFAZ.",
                $"/{root.Name.LocalName}"));

        return new BusinessFileAnalysisResult(findings, references);
    }

    public Task<BusinessFileGeneratedArtifact?> GenerateAsync(
        BusinessFileGenerationRequest request,
        CancellationToken cancellationToken) =>
        Task.FromResult<BusinessFileGeneratedArtifact?>(null);

    private static void AddSchemaFindings(
        ICollection<BusinessFileFindingData> findings,
        XmlSchemaValidationResult result,
        string schemaVersion,
        string packageVersion,
        string location)
    {
        if (result.IsValid)
        {
            findings.Add(
                new BusinessFileFindingData(
                    "NFE_XSD_VALID",
                    BusinessFileFindingSeverity.Information,
                    $"Estrutura compatível com o schema oficial NF-e/NFC-e {schemaVersion} do pacote {packageVersion}.",
                    location));
        }
        else
        {
            var firstLocation = result.FirstLine is int line
                ? result.FirstPosition is int position
                    ? $" O primeiro problema foi localizado na linha {line}, posição {position}."
                    : $" O primeiro problema foi localizado na linha {line}."
                : string.Empty;
            findings.Add(
                new BusinessFileFindingData(
                    "NFE_XSD_INVALID",
                    BusinessFileFindingSeverity.Error,
                    $"A estrutura não é compatível com o schema oficial NF-e/NFC-e {schemaVersion} do pacote {packageVersion}: {result.ErrorCount} erro(s) encontrado(s).{firstLocation}",
                    location,
                    "Exporte novamente o XML pelo sistema emissor e confira se o leiaute selecionado é o 4.00."));
        }

        if (result.WarningCount > 0)
        {
            findings.Add(
                new BusinessFileFindingData(
                    "NFE_XSD_WARNING",
                    BusinessFileFindingSeverity.Warning,
                    $"A validação XSD registrou {result.WarningCount} aviso(s) estrutural(is).",
                    location,
                    "Revise o XML no sistema emissor antes de usá-lo no processo contábil."));
        }
    }

    private static void AddPartyFinding(
        ICollection<BusinessFileFindingData> findings,
        XElement? party,
        XNamespace ns,
        string code,
        string label,
        string location)
    {
        if (party is null)
        {
            return;
        }

        var name = Value(party, ns + "xNome") ?? "nome não informado";
        var taxId = Value(party, ns + "CNPJ") ?? Value(party, ns + "CPF");
        findings.Add(
            new BusinessFileFindingData(
                code,
                BusinessFileFindingSeverity.Information,
                $"{label}: {name}; documento {MaskIdentifier(taxId)}.",
                location));
    }

    private static string? Value(XElement? parent, XName name)
    {
        var value = parent?.Element(name)?.Value.Trim();
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static decimal? DecimalValue(XElement? parent, XName name) =>
        decimal.TryParse(
            Value(parent, name),
            NumberStyles.Number,
            CultureInfo.InvariantCulture,
            out var value)
            ? value
            : null;

    private static string FormatIssuedAt(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "não informada";
        }

        if (DateOnly.TryParseExact(
                value,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var date))
        {
            return date.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("pt-BR"));
        }

        return DateTimeOffset.TryParse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces,
                out var issuedAt)
            ? issuedAt.ToString(
                "dd/MM/yyyy 'às' HH:mm",
                CultureInfo.GetCultureInfo("pt-BR"))
            : value;
    }

    private static string FormatMoney(decimal? value) =>
        value is decimal amount
            ? $"R$ {amount.ToString("N2", CultureInfo.GetCultureInfo("pt-BR"))}"
            : "não informado";

    private static string FormatFromModel(string? model) => model switch
    {
        "55" => "NF-e",
        "65" => "NFC-e",
        _ => "NF-e/NFC-e",
    };

    private static string MaskAccessKey(string value) =>
        $"{value[..4]}…{value[^8..]}";

    private static string MaskIdentifier(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "não informado";
        }

        var normalized = value.Trim();
        return normalized.Length <= 4
            ? new string('*', normalized.Length)
            : $"{new string('*', normalized.Length - 4)}{normalized[^4..]}";
    }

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

