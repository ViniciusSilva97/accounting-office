using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class NFeEventXmlBusinessFilePreviewBuilder : IBusinessFilePreviewBuilder
{
    private const string NamespaceUri = "http://www.portalfiscal.inf.br/nfe";

    public string Name => nameof(NFeEventXmlBusinessFilePreviewBuilder);
    public string Version => "1.0.0";
    public int Priority => 110;

    public bool CanBuild(BusinessFileProbe probe)
    {
        var prefix = Encoding.UTF8.GetString(probe.Prefix.Span)
            .TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        return prefix.Contains(NamespaceUri, StringComparison.Ordinal)
            && (ContainsRoot(prefix, "evento") || ContainsRoot(prefix, "procEventoNFe"));
    }

    public async Task<BusinessFilePreview> BuildAsync(
        BusinessFilePreviewInput input,
        CancellationToken cancellationToken)
    {
        if (input.Content.CanSeek)
        {
            input.Content.Position = 0;
        }

        using var reader = NFeEventXmlBusinessFileHandler.CreateReader(input.Content);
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
        var eventElement = root.Name.LocalName == "evento"
            ? root
            : root.Descendants(ns + "evento").FirstOrDefault();
        var eventInfo = eventElement?.Element(ns + "infEvento")
            ?? throw new XmlException("O XML não contém o grupo infEvento do evento.");
        var details = eventInfo.Element(ns + "detEvento");
        var response = root.Descendants(ns + "retEvento")
            .Select(element => element.Element(ns + "infEvento"))
            .FirstOrDefault(element => element is not null);

        var eventType = NFeEventXmlBusinessFileHandler.Value(eventInfo, ns + "tpEvento");
        var eventLabel = NFeEventXmlBusinessFileHandler.EventLabel(eventType);
        var occurredAt = NFeEventXmlBusinessFileHandler.FormatDateTime(
            NFeEventXmlBusinessFileHandler.Value(eventInfo, ns + "dhEvento"));
        var sequence = NFeEventXmlBusinessFileHandler.Display(
            NFeEventXmlBusinessFileHandler.Value(eventInfo, ns + "nSeqEvento"));
        var layout = (string?)eventElement.Attribute("versao")
            ?? (string?)root.Attribute("versao")
            ?? "não informado";

        var sections = new List<BusinessFilePreviewSection>
        {
            new(
                "Identificação do evento",
                CompactFields(
                    new("Tipo", eventLabel, true),
                    new("Data e hora", occurredAt, true),
                    new("Sequência", sequence),
                    new("Leiaute", layout),
                    new("Ambiente declarado", EnvironmentLabel(
                        NFeEventXmlBusinessFileHandler.Value(eventInfo, ns + "tpAmb"))),
                    new("Órgão", StateAgencyLabel(
                        NFeEventXmlBusinessFileHandler.Value(eventInfo, ns + "cOrgao"))))),
            new(
                "NF-e relacionada",
                [
                    new(
                        "Chave de acesso",
                        NFeEventXmlBusinessFileHandler.MaskAccessKey(
                            NFeEventXmlBusinessFileHandler.Value(eventInfo, ns + "chNFe")),
                        true),
                ]),
        };

        var author = NFeEventXmlBusinessFileHandler.Value(eventInfo, ns + "CNPJ")
            ?? NFeEventXmlBusinessFileHandler.Value(eventInfo, ns + "CPF");
        if (author is not null)
        {
            sections.Add(
                new BusinessFilePreviewSection(
                    "Autor do evento",
                    [
                        new(
                            "CNPJ/CPF",
                            NFeEventXmlBusinessFileHandler.MaskIdentifier(author)),
                    ]));
        }

        var justification = NFeEventXmlBusinessFileHandler.Display(
            NFeEventXmlBusinessFileHandler.Value(details, ns + "xJust"),
            maximumLength: 500);
        var originalProtocol = NFeEventXmlBusinessFileHandler.MaskIdentifier(
            NFeEventXmlBusinessFileHandler.Value(details, ns + "nProt"));
        if (details is not null)
        {
            sections.Add(
                new BusinessFilePreviewSection(
                    "Detalhes declarados",
                    CompactFields(
                        new(
                            "Descrição",
                            NFeEventXmlBusinessFileHandler.Display(
                                NFeEventXmlBusinessFileHandler.Value(details, ns + "descEvento"))),
                        new("Justificativa", justification),
                        new("Protocolo da NF-e", originalProtocol))));
        }

        if (response is not null)
        {
            sections.Add(
                new BusinessFilePreviewSection(
                    "Retorno informado no arquivo",
                    CompactFields(
                        new(
                            "Código",
                            NFeEventXmlBusinessFileHandler.Display(
                                NFeEventXmlBusinessFileHandler.Value(response, ns + "cStat"))),
                        new(
                            "Descrição",
                            NFeEventXmlBusinessFileHandler.Display(
                                NFeEventXmlBusinessFileHandler.Value(response, ns + "xMotivo")),
                            true),
                        new(
                            "Recebimento",
                            NFeEventXmlBusinessFileHandler.FormatDateTime(
                                NFeEventXmlBusinessFileHandler.Value(response, ns + "dhRegEvento"))),
                        new(
                            "Protocolo do evento",
                            NFeEventXmlBusinessFileHandler.MaskIdentifier(
                                NFeEventXmlBusinessFileHandler.Value(response, ns + "nProt"))))));
        }

        return new BusinessFilePreview(
            eventLabel,
            eventLabel,
            $"{occurredAt} · sequência {sequence}",
            Name,
            Version,
            sections,
            [],
            "Esta é uma visualização operacional dos dados declarados no XML. Ela não transmite, aplica ou confirma o evento na SEFAZ, não altera a NF-e relacionada e não modifica o arquivo original.");
    }

    private static IReadOnlyList<BusinessFilePreviewField> CompactFields(
        params BusinessFilePreviewField[] fields) =>
        fields.Where(field => field.Value is not ("Não informado" or "não informada")).ToArray();

    private static string EnvironmentLabel(string? value) => value switch
    {
        "1" => "Produção",
        "2" => "Homologação",
        _ => NFeEventXmlBusinessFileHandler.Display(value),
    };

    private static string StateAgencyLabel(string? value) => value switch
    {
        "11" => "Rondônia (RO)",
        "12" => "Acre (AC)",
        "13" => "Amazonas (AM)",
        "14" => "Roraima (RR)",
        "15" => "Pará (PA)",
        "16" => "Amapá (AP)",
        "17" => "Tocantins (TO)",
        "21" => "Maranhão (MA)",
        "22" => "Piauí (PI)",
        "23" => "Ceará (CE)",
        "24" => "Rio Grande do Norte (RN)",
        "25" => "Paraíba (PB)",
        "26" => "Pernambuco (PE)",
        "27" => "Alagoas (AL)",
        "28" => "Sergipe (SE)",
        "29" => "Bahia (BA)",
        "31" => "Minas Gerais (MG)",
        "32" => "Espírito Santo (ES)",
        "33" => "Rio de Janeiro (RJ)",
        "35" => "São Paulo (SP)",
        "41" => "Paraná (PR)",
        "42" => "Santa Catarina (SC)",
        "43" => "Rio Grande do Sul (RS)",
        "50" => "Mato Grosso do Sul (MS)",
        "51" => "Mato Grosso (MT)",
        "52" => "Goiás (GO)",
        "53" => "Distrito Federal (DF)",
        "90" => "Ambiente Nacional",
        "91" => "Suframa",
        _ => NFeEventXmlBusinessFileHandler.Display(value),
    };

    private static bool ContainsRoot(string prefix, string localName) =>
        prefix.Contains($"<{localName}", StringComparison.Ordinal)
        || prefix.Contains($":{localName}", StringComparison.Ordinal);
}
