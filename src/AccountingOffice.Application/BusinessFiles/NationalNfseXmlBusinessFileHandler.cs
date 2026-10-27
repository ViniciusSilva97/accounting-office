using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using AccountingOffice.Domain.BusinessFiles;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class NationalNfseXmlBusinessFileHandler : IBusinessFileHandler
{
    internal const string NamespaceUri = "http://www.sped.fazenda.gov.br/nfse";
    private const long MaximumXmlCharacters = 5_000_000;
    private readonly BusinessFileSchemaCatalog _schemaCatalog;

    public NationalNfseXmlBusinessFileHandler()
        : this(BusinessFileSchemaCatalog.Default)
    {
    }

    public NationalNfseXmlBusinessFileHandler(BusinessFileSchemaCatalog schemaCatalog)
    {
        _schemaCatalog = schemaCatalog
            ?? throw new ArgumentNullException(nameof(schemaCatalog));
    }

    public string Name => nameof(NationalNfseXmlBusinessFileHandler);
    public string Version => "1.1.0";
    public int Priority => 105;

    public bool CanHandle(BusinessFileProbe probe)
    {
        var prefix = Encoding.UTF8.GetString(probe.Prefix.Span)
            .TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        return prefix.Contains(NamespaceUri, StringComparison.Ordinal)
            && ContainsRoot(prefix, "NFSe");
    }

    public async Task<BusinessFileDetection> DetectAsync(
        BusinessFileProbe probe,
        CancellationToken cancellationToken)
    {
        await using var content = new MemoryStream(probe.Prefix.ToArray());
        using var reader = CreateReader(content);

        while (await reader.ReadAsync())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (reader.NamespaceURI != NamespaceUri || reader.LocalName != "NFSe")
            {
                throw new XmlException("A raiz não corresponde a uma NFS-e do padrão nacional.");
            }

            var version = reader.GetAttribute("versao");
            return new BusinessFileDetection(
                "NFS-e nacional",
                string.IsNullOrWhiteSpace(version) ? "não informada" : version,
                0.99m,
                "Namespace oficial e raiz NFSe do padrão nacional reconhecidos.");
        }

        throw new XmlException("O XML não possui uma raiz NFS-e reconhecida.");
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
        if (root.Name.NamespaceName != NamespaceUri || root.Name.LocalName != "NFSe")
        {
            throw new XmlException("A raiz não corresponde a uma NFS-e do padrão nacional.");
        }

        XNamespace ns = NamespaceUri;
        var information = root.Element(ns + "infNFSe");
        if (information is null)
        {
            return new BusinessFileAnalysisResult(
                [
                    new BusinessFileFindingData(
                        "NFSE_INFO_MISSING",
                        BusinessFileFindingSeverity.Error,
                        "O XML possui namespace nacional de NFS-e, mas não contém o grupo infNFSe.",
                        "/NFSe",
                        "Confirme se o XML exportado pelo emissor está completo."),
                ]);
        }

        var findings = new List<BusinessFileFindingData>();
        var layout = (string?)root.Attribute("versao")
            ?? input.Detection.LayoutVersion;
        var number = Value(information, ns + "nNFSe");
        var processedAt = Value(information, ns + "dhProc");
        var dps = information.Element(ns + "DPS")?.Element(ns + "infDPS");
        var competence = Value(dps, ns + "dCompet");

        findings.Add(
            new BusinessFileFindingData(
                "NFSE_DOCUMENT_IDENTIFIED",
                BusinessFileFindingSeverity.Information,
                $"NFS-e nacional identificada: número {number ?? "não informado"}, competência {FormatDate(competence)}, processamento {FormatDateTime(processedAt)}.",
                "/NFSe/infNFSe"));

        if (!_schemaCatalog.TryGetActive(
                BusinessFileSchemaCatalog.NationalNfseDocumentType,
                layout,
                out var schemaPackage))
        {
            var supportedLayouts = _schemaCatalog.GetActiveLayoutVersions(
                BusinessFileSchemaCatalog.NationalNfseDocumentType);
            findings.Add(
                new BusinessFileFindingData(
                    "NFSE_LAYOUT_UNSUPPORTED",
                    BusinessFileFindingSeverity.Error,
                    $"O leiaute {Display(layout)} foi reconhecido, mas não possui pacote XSD ativo. Leiautes disponíveis: {string.Join(", ", supportedLayouts)}.",
                    "/NFSe/@versao",
                    "Exporte novamente a NFS-e no leiaute nacional disponível ou atualize o catálogo de schemas."));
        }
        else
        {
            var schemaValidator = BusinessFileXmlSchemaValidator.ForPackage(schemaPackage);
            var validation = schemaValidator.Validate(root);
            if (validation.IsValid)
            {
                findings.Add(
                    new BusinessFileFindingData(
                        "NFSE_XSD_VALID",
                        BusinessFileFindingSeverity.Information,
                        $"Estrutura compatível com o XSD oficial local {schemaValidator.SchemaVersion} do pacote {schemaValidator.PackageVersion}.",
                        "/NFSe"));
            }
            else
            {
                findings.Add(
                    new BusinessFileFindingData(
                        "NFSE_XSD_INVALID",
                        BusinessFileFindingSeverity.Error,
                        BuildSchemaFailureMessage(validation, schemaValidator.PackageVersion),
                        BuildSchemaLocation(validation),
                        "Solicite um novo XML ao emissor e valide se ele foi exportado no leiaute nacional correto."));
            }

            if (validation.WarningCount > 0)
            {
                findings.Add(
                    new BusinessFileFindingData(
                        "NFSE_XSD_WARNING",
                        BusinessFileFindingSeverity.Warning,
                        $"A validação XSD registrou {validation.WarningCount} aviso(s) no pacote {schemaValidator.PackageVersion}.",
                        BuildSchemaLocation(validation),
                        "Revise o XML no sistema emissor antes do uso contábil."));
            }
        }

        var accessKey = NormalizeKey(
            (string?)information.Attribute("id")
            ?? (string?)information.Attribute("Id"));
        if (IsExpectedKey(accessKey))
        {
            findings.Add(
                new BusinessFileFindingData(
                    "NFSE_ACCESS_KEY_IDENTIFIED",
                    BusinessFileFindingSeverity.Information,
                    $"Identificador nacional: {MaskKey(accessKey)}.",
                    "/NFSe/infNFSe/@id"));
        }
        else
        {
            findings.Add(
                new BusinessFileFindingData(
                    "NFSE_ACCESS_KEY_INVALID",
                    BusinessFileFindingSeverity.Warning,
                    "O identificador nacional não foi encontrado no formato esperado.",
                    "/NFSe/infNFSe/@id",
                    "Confirme a integridade do XML exportado pelo emissor."));
        }

        AddPartyFinding(
            findings,
            dps?.Element(ns + "prest"),
            ns,
            "NFSE_PROVIDER_IDENTIFIED",
            "Prestador",
            "/NFSe/infNFSe/DPS/infDPS/prest");
        AddPartyFinding(
            findings,
            dps?.Element(ns + "toma"),
            ns,
            "NFSE_CUSTOMER_IDENTIFIED",
            "Tomador",
            "/NFSe/infNFSe/DPS/infDPS/toma");

        var service = dps?.Element(ns + "serv")?.Element(ns + "cServ");
        var serviceCode = Value(service, ns + "cTribNac");
        var serviceDescription = Value(service, ns + "xDescServ");
        if (serviceCode is not null || serviceDescription is not null)
        {
            findings.Add(
                new BusinessFileFindingData(
                    "NFSE_SERVICE_IDENTIFIED",
                    BusinessFileFindingSeverity.Information,
                    $"Serviço declarado: código nacional {Display(serviceCode)}; descrição presente para conferência na visualização.",
                    "/NFSe/infNFSe/DPS/infDPS/serv/cServ"));
        }

        var declaredValues = dps?.Element(ns + "valores");
        var serviceAmount = Value(
            declaredValues?.Element(ns + "vServPrest"),
            ns + "vServ");
        var calculatedValues = information.Element(ns + "valores");
        var netAmount = Value(calculatedValues, ns + "vLiq");
        var issAmount = Value(calculatedValues, ns + "vISSQN");
        if (serviceAmount is not null || netAmount is not null || issAmount is not null)
        {
            findings.Add(
                new BusinessFileFindingData(
                    "NFSE_TOTALS_IDENTIFIED",
                    BusinessFileFindingSeverity.Information,
                    $"Valores declarados: serviço {FormatMoney(serviceAmount)}; ISSQN {FormatMoney(issAmount)}; líquido {FormatMoney(netAmount)}.",
                    "/NFSe/infNFSe/valores"));
        }

        findings.Add(
            new BusinessFileFindingData(
                "NFSE_STRUCTURAL_INSPECTION_COMPLETED",
                BusinessFileFindingSeverity.Information,
                "Inspeção estrutural concluída. A validação XSD é informada em resultado separado; a análise não valida assinatura, não consulta o Ambiente de Dados Nacional e não substitui o DANFS-e.",
                "/NFSe"));

        return new BusinessFileAnalysisResult(findings);
    }

    public Task<BusinessFileGeneratedArtifact?> GenerateAsync(
        BusinessFileGenerationRequest request,
        CancellationToken cancellationToken) =>
        Task.FromResult<BusinessFileGeneratedArtifact?>(null);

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
        var taxId = Value(party, ns + "CNPJ")
            ?? Value(party, ns + "CPF")
            ?? Value(party, ns + "NIF");
        findings.Add(
            new BusinessFileFindingData(
                code,
                BusinessFileFindingSeverity.Information,
                $"{label}: {Display(name)}; documento {MaskIdentifier(taxId)}.",
                location));
    }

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
        return normalized.Length <= maximumLength
            ? normalized
            : $"{normalized[..maximumLength]}…";
    }

    internal static string FormatDate(string? value)
    {
        if (DateOnly.TryParseExact(
                value,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var date))
        {
            return date.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("pt-BR"));
        }

        return string.IsNullOrWhiteSpace(value) ? "não informada" : Display(value);
    }

    internal static string FormatDateTime(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "não informado";
        }

        return DateTimeOffset.TryParse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces,
                out var dateTime)
            ? dateTime.ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.GetCultureInfo("pt-BR"))
            : Display(value);
    }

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

    internal static string? NormalizeKey(string? value)
    {
        var normalized = value?.Trim();
        return normalized?.StartsWith("ID", StringComparison.OrdinalIgnoreCase) == true
            ? normalized[2..]
            : normalized;
    }

    internal static string MaskKey(string? value) =>
        IsExpectedKey(value)
            ? $"{value![..4]}…{value![^8..]}"
            : "Não informado";

    internal static bool IsExpectedKey(string? value) =>
        value is { Length: >= 44 and <= 60 }
        && value.All(char.IsLetterOrDigit);

    private static string BuildSchemaFailureMessage(
        XmlSchemaValidationResult validation,
        string packageVersion)
    {
        var position = validation.FirstLine is null
            ? string.Empty
            : $"; primeira ocorrência na linha {validation.FirstLine}"
                + (validation.FirstPosition is null
                    ? string.Empty
                    : $", posição {validation.FirstPosition}");
        return $"Estrutura incompatível com o XSD oficial local do pacote {packageVersion}: "
            + $"{validation.ErrorCount} erro(s){position}.";
    }

    private static string BuildSchemaLocation(XmlSchemaValidationResult validation) =>
        validation.FirstLine is null
            ? "/NFSe"
            : $"linha {validation.FirstLine}"
                + (validation.FirstPosition is null
                    ? string.Empty
                    : $", posição {validation.FirstPosition}");

    private static bool ContainsRoot(string prefix, string localName) =>
        prefix.Contains($"<{localName}", StringComparison.Ordinal)
        || prefix.Contains($":{localName}", StringComparison.Ordinal);

    internal static XmlReader CreateReader(Stream content) =>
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
