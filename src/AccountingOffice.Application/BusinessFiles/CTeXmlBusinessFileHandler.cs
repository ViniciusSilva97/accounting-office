using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using AccountingOffice.Domain.BusinessFiles;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class CTeXmlBusinessFileHandler : IBusinessFileHandler
{
    internal const string NamespaceUri = "http://www.portalfiscal.inf.br/cte";
    private const long MaximumXmlCharacters = 5_000_000;
    private readonly BusinessFileSchemaCatalog _schemaCatalog;

    public CTeXmlBusinessFileHandler()
        : this(BusinessFileSchemaCatalog.Default)
    {
    }

    public CTeXmlBusinessFileHandler(BusinessFileSchemaCatalog schemaCatalog)
    {
        _schemaCatalog = schemaCatalog
            ?? throw new ArgumentNullException(nameof(schemaCatalog));
    }

    public string Name => nameof(CTeXmlBusinessFileHandler);
    public string Version => "1.1.0";
    public int Priority => 104;

    public bool CanHandle(BusinessFileProbe probe)
    {
        var prefix = Encoding.UTF8.GetString(probe.Prefix.Span)
            .TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        return prefix.Contains(NamespaceUri, StringComparison.Ordinal)
            && (ContainsRoot(prefix, "CTe") || ContainsRoot(prefix, "cteProc"));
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
            if (reader.NodeType != XmlNodeType.Element || reader.NamespaceURI != NamespaceUri)
            {
                continue;
            }

            if (rootName is null)
            {
                if (reader.LocalName is not ("CTe" or "cteProc"))
                {
                    throw new XmlException("A raiz não corresponde a um CT-e.");
                }

                rootName = reader.LocalName;
                version = reader.GetAttribute("versao");
            }

            if (reader.LocalName == "infCte")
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
            throw new XmlException("O XML não possui uma raiz CT-e reconhecida.");
        }

        return new BusinessFileDetection(
            model == "57" ? "CT-e" : "CT-e (modelo não suportado)",
            string.IsNullOrWhiteSpace(version) ? "não informada" : version,
            model == "57" ? 0.99m : 0.95m,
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
        var document = await XDocument.LoadAsync(reader, LoadOptions.SetLineInfo, cancellationToken);
        var root = document.Root ?? throw new XmlException("O XML não possui elemento raiz.");
        if (root.Name.NamespaceName != NamespaceUri
            || root.Name.LocalName is not ("CTe" or "cteProc"))
        {
            throw new XmlException("A raiz não corresponde a um CT-e.");
        }

        XNamespace ns = NamespaceUri;
        var infCte = root.Name.LocalName == "CTe"
            ? root.Element(ns + "infCte")
            : root.Descendants(ns + "infCte").FirstOrDefault();
        if (infCte is null)
        {
            return new BusinessFileAnalysisResult(
                [new BusinessFileFindingData(
                    "CTE_INFO_MISSING",
                    BusinessFileFindingSeverity.Error,
                    "O XML possui namespace de CT-e, mas não contém o grupo infCte.",
                    $"/{root.Name.LocalName}",
                    "Confirme se o XML exportado pelo emissor está completo.")]);
        }

        var findings = new List<BusinessFileFindingData>();
        var references = new List<BusinessFileReferenceData>();
        var version = (string?)infCte.Attribute("versao") ?? input.Detection.LayoutVersion;
        var ide = infCte.Element(ns + "ide");
        var model = Value(ide, ns + "mod");
        var number = Value(ide, ns + "nCT");
        var series = Value(ide, ns + "serie");
        var issuedAt = Value(ide, ns + "dhEmi");

        findings.Add(new BusinessFileFindingData(
            "CTE_DOCUMENT_IDENTIFIED",
            BusinessFileFindingSeverity.Information,
            $"CT-e identificado: número {Display(number)}, série {Display(series)}, emissão {FormatDateTime(issuedAt)}.",
            $"/{root.Name.LocalName}/CTe/infCte/ide"));

        if (!_schemaCatalog.TryGetActive(
                BusinessFileSchemaCatalog.CTeDocumentType,
                version,
                out var schemaPackage))
        {
            var supportedLayouts = string.Join(
                ", ",
                _schemaCatalog.GetActiveLayoutVersions(BusinessFileSchemaCatalog.CTeDocumentType));
            findings.Add(new BusinessFileFindingData(
                "CTE_LAYOUT_UNSUPPORTED",
                BusinessFileFindingSeverity.Error,
                $"O leiaute {Display(version)} foi reconhecido, mas os pacotes ativos suportam: {supportedLayouts}.",
                $"/{root.Name.LocalName}/CTe/infCte/@versao",
                $"Exporte novamente o CT-e em um leiaute suportado ({supportedLayouts}) ou aguarde um adaptador compatível."));
        }
        else
        {
            var cte = root.Name.LocalName == "CTe" ? root : root.Element(ns + "CTe");
            if (cte is not null)
            {
                var schemaValidator = BusinessFileXmlSchemaValidator.ForPackage(schemaPackage);
                AddSchemaFindings(
                    findings,
                    schemaValidator.Validate(cte),
                    schemaValidator.SchemaVersion,
                    schemaValidator.PackageVersion,
                    $"/{root.Name.LocalName}/CTe");
            }
        }

        if (model != "57")
        {
            findings.Add(new BusinessFileFindingData(
                "CTE_MODEL_UNSUPPORTED",
                BusinessFileFindingSeverity.Error,
                $"O modelo {Display(model)} não corresponde ao CT-e modelo 57.",
                $"/{root.Name.LocalName}/CTe/infCte/ide/mod",
                "Use o adaptador específico do documento informado."));
        }

        var accessKey = NormalizeAccessKey((string?)infCte.Attribute("Id"));
        if (accessKey is { Length: 44 } && accessKey.All(char.IsDigit))
        {
            references.Add(BusinessFileReferenceHasher.Create(
                BusinessFileReferenceHasher.CTeAccessKeyScheme,
                accessKey,
                BusinessFileReferenceRole.PrimaryDocument));
            findings.Add(new BusinessFileFindingData(
                "CTE_ACCESS_KEY_IDENTIFIED",
                BusinessFileFindingSeverity.Information,
                $"Chave de acesso identificada: {MaskAccessKey(accessKey)}.",
                $"/{root.Name.LocalName}/CTe/infCte/@Id"));
        }
        else
        {
            findings.Add(new BusinessFileFindingData(
                "CTE_ACCESS_KEY_INVALID",
                BusinessFileFindingSeverity.Warning,
                "A chave de acesso não foi encontrada no formato esperado de 44 dígitos.",
                $"/{root.Name.LocalName}/CTe/infCte/@Id",
                "Confirme a integridade do XML exportado pelo emissor."));
        }

        AddPartyFinding(findings, infCte.Element(ns + "emit"), ns, "CTE_ISSUER_IDENTIFIED", "Emitente");
        AddPartyFinding(findings, infCte.Element(ns + "rem"), ns, "CTE_SENDER_IDENTIFIED", "Remetente");
        AddPartyFinding(findings, infCte.Element(ns + "dest"), ns, "CTE_RECIPIENT_IDENTIFIED", "Destinatário");

        var values = infCte.Element(ns + "vPrest");
        if (values is not null)
        {
            findings.Add(new BusinessFileFindingData(
                "CTE_TOTALS_IDENTIFIED",
                BusinessFileFindingSeverity.Information,
                $"Valores declarados: prestação {FormatMoney(Value(values, ns + "vTPrest"))}; recebimento {FormatMoney(Value(values, ns + "vRec"))}.",
                $"/{root.Name.LocalName}/CTe/infCte/vPrest"));
        }

        var protocol = root.Descendants(ns + "nProt")
            .Select(element => element.Value.Trim())
            .FirstOrDefault(value => value.Length > 0);
        if (protocol is not null)
        {
            findings.Add(new BusinessFileFindingData(
                "CTE_PROTOCOL_IDENTIFIED",
                BusinessFileFindingSeverity.Information,
                $"Protocolo presente: {MaskIdentifier(protocol)}.",
                $"/{root.Name.LocalName}/protCTe/infProt/nProt"));
        }

        findings.Add(new BusinessFileFindingData(
            "CTE_STRUCTURAL_INSPECTION_COMPLETED",
            BusinessFileFindingSeverity.Information,
            "Inspeção estrutural concluída. O resultado não recalcula tributos, não verifica assinatura digital e não consulta a SEFAZ.",
            $"/{root.Name.LocalName}"));

        return new BusinessFileAnalysisResult(findings, references);
    }

    public Task<BusinessFileGeneratedArtifact?> GenerateAsync(
        BusinessFileGenerationRequest request,
        CancellationToken cancellationToken) =>
        Task.FromResult<BusinessFileGeneratedArtifact?>(null);

    internal static string? Value(XElement? parent, XName name)
    {
        var value = parent?.Element(name)?.Value.Trim();
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    internal static string Display(string? value, int maximumLength = 180)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "Não informado";
        }

        var normalized = string.Join(' ', value.Split(
            [' ', '\t', '\r', '\n'],
            StringSplitOptions.RemoveEmptyEntries));
        return normalized.Length <= maximumLength ? normalized : $"{normalized[..maximumLength]}…";
    }

    internal static string FormatDateTime(string? value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var date)
            ? date.ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.GetCultureInfo("pt-BR"))
            : Display(value);

    internal static string FormatMoney(string? value) =>
        decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount)
            ? $"R$ {amount.ToString("N2", CultureInfo.GetCultureInfo("pt-BR"))}"
            : Display(value);

    internal static string MaskIdentifier(string? value)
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

    internal static string? NormalizeAccessKey(string? value)
    {
        var normalized = value?.Trim();
        return normalized?.StartsWith("CTe", StringComparison.Ordinal) == true ? normalized[3..] : normalized;
    }

    internal static string MaskAccessKey(string? value) =>
        value is { Length: 44 } && value.All(char.IsDigit)
            ? $"{value[..4]}…{value[^8..]}"
            : "Não informado";

    internal static XmlReader CreateReader(Stream content) =>
        XmlReader.Create(content, new XmlReaderSettings
        {
            Async = true,
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaximumXmlCharacters,
            IgnoreComments = true,
        });

    private static void AddPartyFinding(
        ICollection<BusinessFileFindingData> findings,
        XElement? party,
        XNamespace ns,
        string code,
        string label)
    {
        if (party is null)
        {
            return;
        }

        var name = Value(party, ns + "xNome") ?? "nome não informado";
        var identifier = Value(party, ns + "CNPJ") ?? Value(party, ns + "CPF");
        findings.Add(new BusinessFileFindingData(
            code,
            BusinessFileFindingSeverity.Information,
            $"{label}: {name}; documento {MaskIdentifier(identifier)}.",
            $"/CTe/infCte/{party.Name.LocalName}"));
    }

    private static void AddSchemaFindings(
        ICollection<BusinessFileFindingData> findings,
        XmlSchemaValidationResult result,
        string schemaVersion,
        string packageVersion,
        string location)
    {
        if (result.IsValid)
        {
            findings.Add(new BusinessFileFindingData(
                "CTE_XSD_VALID",
                BusinessFileFindingSeverity.Information,
                $"Estrutura geral compatível com o schema oficial CT-e {schemaVersion} do pacote {packageVersion}.",
                location));
        }
        else
        {
            var firstLocation = result.FirstLine is int line
                ? result.FirstPosition is int position
                    ? $" O primeiro problema foi localizado na linha {line}, posição {position}."
                    : $" O primeiro problema foi localizado na linha {line}."
                : string.Empty;
            findings.Add(new BusinessFileFindingData(
                "CTE_XSD_INVALID",
                BusinessFileFindingSeverity.Error,
                $"A estrutura geral não é compatível com o schema oficial CT-e {schemaVersion} do pacote {packageVersion}: {result.ErrorCount} erro(s) encontrado(s).{firstLocation}",
                location,
                "Exporte novamente o XML pelo sistema emissor e confira se o leiaute selecionado é o 4.00."));
        }

        if (result.WarningCount > 0)
        {
            findings.Add(new BusinessFileFindingData(
                "CTE_XSD_WARNING",
                BusinessFileFindingSeverity.Warning,
                $"A validação XSD registrou {result.WarningCount} aviso(s) estrutural(is).",
                location,
                "Revise o XML no sistema emissor antes de usá-lo no processo contábil."));
        }
    }

    private static bool ContainsRoot(string prefix, string localName) =>
        prefix.Contains($"<{localName}", StringComparison.Ordinal)
        || prefix.Contains($":{localName}", StringComparison.Ordinal);
}
