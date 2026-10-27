using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using AccountingOffice.Domain.BusinessFiles;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class NFeEventXmlBusinessFileHandler : IBusinessFileHandler
{
    private const string NamespaceUri = "http://www.portalfiscal.inf.br/nfe";
    private const long MaximumXmlCharacters = 5_000_000;

    public string Name => nameof(NFeEventXmlBusinessFileHandler);
    public string Version => "1.1.0";
    public int Priority => 110;

    public bool CanHandle(BusinessFileProbe probe)
    {
        var prefix = Encoding.UTF8.GetString(probe.Prefix.Span)
            .TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        return prefix.Contains(NamespaceUri, StringComparison.Ordinal)
            && (ContainsRoot(prefix, "evento") || ContainsRoot(prefix, "procEventoNFe"));
    }

    public async Task<BusinessFileDetection> DetectAsync(
        BusinessFileProbe probe,
        CancellationToken cancellationToken)
    {
        await using var content = new MemoryStream(probe.Prefix.ToArray());
        using var reader = CreateReader(content);
        string? rootName = null;
        string? version = null;
        string? eventType = null;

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
                if (reader.LocalName is not ("evento" or "procEventoNFe"))
                {
                    throw new XmlException("A raiz não corresponde a um evento de NF-e.");
                }

                rootName = reader.LocalName;
                version = reader.GetAttribute("versao");
            }

            if (reader.LocalName == "evento")
            {
                version = reader.GetAttribute("versao") ?? version;
            }

            if (reader.LocalName == "tpEvento")
            {
                eventType = (await reader.ReadElementContentAsStringAsync()).Trim();
                break;
            }
        }

        if (rootName is null)
        {
            throw new XmlException("O XML não possui uma raiz de evento de NF-e reconhecida.");
        }

        return new BusinessFileDetection(
            EventLabel(eventType),
            string.IsNullOrWhiteSpace(version) ? "não informada" : version,
            eventType == "110111" ? 0.99m : 0.95m,
            $"Namespace oficial, raiz {rootName} e evento {eventType ?? "não localizado"} reconhecidos.");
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
            || root.Name.LocalName is not ("evento" or "procEventoNFe"))
        {
            throw new XmlException("A raiz não corresponde a um evento de NF-e.");
        }

        XNamespace ns = NamespaceUri;
        var eventInfo = root.Name.LocalName == "evento"
            ? root.Element(ns + "infEvento")
            : root.Descendants(ns + "evento")
                .Select(element => element.Element(ns + "infEvento"))
                .FirstOrDefault(element => element is not null);
        if (eventInfo is null)
        {
            return new BusinessFileAnalysisResult(
                [
                    new BusinessFileFindingData(
                        "NFE_EVENT_INFO_MISSING",
                        BusinessFileFindingSeverity.Error,
                        "O XML possui namespace de NF-e, mas não contém o grupo infEvento do evento.",
                        $"/{root.Name.LocalName}",
                        "Confirme se o evento exportado pelo sistema emissor está completo."),
                ]);
        }

        var findings = new List<BusinessFileFindingData>();
        var references = new List<BusinessFileReferenceData>();
        var eventType = Value(eventInfo, ns + "tpEvento");
        var sequence = Value(eventInfo, ns + "nSeqEvento");
        var occurredAt = Value(eventInfo, ns + "dhEvento");
        var version = (string?)eventInfo.Parent?.Attribute("versao")
            ?? input.Detection.LayoutVersion;
        var eventLabel = EventLabel(eventType);

        findings.Add(
            new BusinessFileFindingData(
                "NFE_EVENT_IDENTIFIED",
                BusinessFileFindingSeverity.Information,
                $"{eventLabel} identificado: sequência {sequence ?? "não informada"}, data {FormatDateTime(occurredAt)}.",
                $"/{root.Name.LocalName}/evento/infEvento"));

        if (!string.Equals(version, "1.00", StringComparison.Ordinal))
        {
            findings.Add(
                new BusinessFileFindingData(
                    "NFE_EVENT_LAYOUT_UNSUPPORTED",
                    BusinessFileFindingSeverity.Error,
                    $"O leiaute {version} foi reconhecido, mas esta versão do adaptador suporta somente o leiaute 1.00.",
                    $"/{root.Name.LocalName}/evento/@versao",
                    "Exporte o evento no leiaute 1.00 ou aguarde um adaptador compatível."));
        }

        var accessKey = Value(eventInfo, ns + "chNFe");
        if (accessKey is { Length: 44 } && accessKey.All(char.IsDigit))
        {
            references.Add(
                BusinessFileReferenceHasher.Create(
                    BusinessFileReferenceHasher.NFeAccessKeyScheme,
                    accessKey,
                    BusinessFileReferenceRole.RelatedDocument));
            findings.Add(
                new BusinessFileFindingData(
                    "NFE_EVENT_ACCESS_KEY_IDENTIFIED",
                    BusinessFileFindingSeverity.Information,
                    $"NF-e relacionada: {MaskAccessKey(accessKey)}.",
                    $"/{root.Name.LocalName}/evento/infEvento/chNFe"));
        }
        else
        {
            findings.Add(
                new BusinessFileFindingData(
                    "NFE_EVENT_ACCESS_KEY_INVALID",
                    BusinessFileFindingSeverity.Warning,
                    "A chave da NF-e relacionada não foi encontrada no formato esperado de 44 dígitos.",
                    $"/{root.Name.LocalName}/evento/infEvento/chNFe",
                    "Confirme a integridade do XML exportado pelo emissor."));
        }

        var author = Value(eventInfo, ns + "CNPJ") ?? Value(eventInfo, ns + "CPF");
        if (author is not null)
        {
            findings.Add(
                new BusinessFileFindingData(
                    "NFE_EVENT_AUTHOR_IDENTIFIED",
                    BusinessFileFindingSeverity.Information,
                    $"Autor do evento: {MaskIdentifier(author)}.",
                    $"/{root.Name.LocalName}/evento/infEvento"));
        }

        var details = eventInfo.Element(ns + "detEvento");
        if (!string.IsNullOrWhiteSpace(Value(details, ns + "xJust")))
        {
            findings.Add(
                new BusinessFileFindingData(
                    "NFE_EVENT_REASON_PRESENT",
                    BusinessFileFindingSeverity.Information,
                    "O evento contém uma justificativa declarada para conferência na visualização.",
                    $"/{root.Name.LocalName}/evento/infEvento/detEvento/xJust"));
        }

        var response = root.Descendants(ns + "retEvento")
            .Select(element => element.Element(ns + "infEvento"))
            .FirstOrDefault(element => element is not null);
        if (response is not null)
        {
            findings.Add(
                new BusinessFileFindingData(
                    "NFE_EVENT_RESPONSE_IDENTIFIED",
                    BusinessFileFindingSeverity.Information,
                    $"Retorno informado no arquivo: código {Display(Value(response, ns + "cStat"))}; {Display(Value(response, ns + "xMotivo"))}; protocolo {MaskIdentifier(Value(response, ns + "nProt"))}.",
                    $"/{root.Name.LocalName}/retEvento/infEvento"));
        }

        findings.Add(
            new BusinessFileFindingData(
                "NFE_EVENT_STRUCTURAL_INSPECTION_COMPLETED",
                BusinessFileFindingSeverity.Information,
                "Inspeção estrutural concluída. Este resultado não aplica o evento à NF-e, não valida XSD e não consulta a SEFAZ.",
                $"/{root.Name.LocalName}"));

        return new BusinessFileAnalysisResult(findings, references);
    }

    public Task<BusinessFileGeneratedArtifact?> GenerateAsync(
        BusinessFileGenerationRequest request,
        CancellationToken cancellationToken) =>
        Task.FromResult<BusinessFileGeneratedArtifact?>(null);

    internal static string EventLabel(string? value) => value switch
    {
        "110110" => "Carta de Correção de NF-e",
        "110111" => "Evento de cancelamento NF-e",
        "110112" => "Cancelamento por substituição de NFC-e",
        "210200" => "Confirmação da operação",
        "210210" => "Ciência da operação",
        "210220" => "Desconhecimento da operação",
        "210240" => "Operação não realizada",
        _ => string.IsNullOrWhiteSpace(value) ? "Evento de NF-e" : $"Evento de NF-e {value}",
    };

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

    internal static string FormatDateTime(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "não informada";
        }

        return DateTimeOffset.TryParse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces,
                out var dateTime)
            ? dateTime.ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.GetCultureInfo("pt-BR"))
            : Display(value);
    }

    internal static string MaskAccessKey(string? value) =>
        value is { Length: 44 } && value.All(char.IsDigit)
            ? $"{value[..4]}…{value[^8..]}"
            : "Não informado";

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
