using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class NationalNfseXmlBusinessFilePreviewBuilder : IBusinessFilePreviewBuilder
{
    public string Name => nameof(NationalNfseXmlBusinessFilePreviewBuilder);
    public string Version => "1.0.0";
    public int Priority => 105;

    public bool CanBuild(BusinessFileProbe probe)
    {
        var prefix = Encoding.UTF8.GetString(probe.Prefix.Span)
            .TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        return prefix.Contains(NationalNfseXmlBusinessFileHandler.NamespaceUri, StringComparison.Ordinal)
            && (prefix.Contains("<NFSe", StringComparison.Ordinal)
                || prefix.Contains(":NFSe", StringComparison.Ordinal));
    }

    public async Task<BusinessFilePreview> BuildAsync(
        BusinessFilePreviewInput input,
        CancellationToken cancellationToken)
    {
        if (input.Content.CanSeek)
        {
            input.Content.Position = 0;
        }

        using var reader = NationalNfseXmlBusinessFileHandler.CreateReader(input.Content);
        var document = await XDocument.LoadAsync(
            reader,
            LoadOptions.SetLineInfo,
            cancellationToken);
        var root = document.Root
            ?? throw new XmlException("O XML não possui elemento raiz.");
        if (root.Name.NamespaceName != NationalNfseXmlBusinessFileHandler.NamespaceUri
            || root.Name.LocalName != "NFSe")
        {
            throw new XmlException("A raiz não corresponde a uma NFS-e do padrão nacional.");
        }

        XNamespace ns = NationalNfseXmlBusinessFileHandler.NamespaceUri;
        var information = root.Element(ns + "infNFSe")
            ?? throw new XmlException("O XML não contém o grupo infNFSe.");
        var dps = information.Element(ns + "DPS")?.Element(ns + "infDPS");
        var service = dps?.Element(ns + "serv");
        var serviceCode = service?.Element(ns + "cServ");
        var declaredValues = dps?.Element(ns + "valores");
        var calculatedValues = information.Element(ns + "valores");
        var ibsCbs = information.Element(ns + "IBSCBS");

        var number = NationalNfseXmlBusinessFileHandler.Display(
            NationalNfseXmlBusinessFileHandler.Value(information, ns + "nNFSe"));
        var processedAt = NationalNfseXmlBusinessFileHandler.FormatDateTime(
            NationalNfseXmlBusinessFileHandler.Value(information, ns + "dhProc"));
        var competence = NationalNfseXmlBusinessFileHandler.FormatDate(
            NationalNfseXmlBusinessFileHandler.Value(dps, ns + "dCompet"));
        var layout = (string?)root.Attribute("versao") ?? "não informado";
        var accessKey = NationalNfseXmlBusinessFileHandler.NormalizeKey(
            (string?)information.Attribute("id")
            ?? (string?)information.Attribute("Id"));

        var sections = new List<BusinessFilePreviewSection>
        {
            new(
                "Identificação",
                CompactFields(
                    new("Documento", "NFS-e nacional", true),
                    new("Número", number, true),
                    new("Competência", competence),
                    new("Processamento", processedAt),
                    new("Leiaute", layout),
                    new(
                        "Identificador nacional",
                        NationalNfseXmlBusinessFileHandler.MaskKey(accessKey)),
                    new(
                        "Local de emissão",
                        NationalNfseXmlBusinessFileHandler.Display(
                            NationalNfseXmlBusinessFileHandler.Value(
                                information,
                                ns + "xLocEmi"))),
                    new(
                        "Local da prestação",
                        NationalNfseXmlBusinessFileHandler.Display(
                            NationalNfseXmlBusinessFileHandler.Value(
                                information,
                                ns + "xLocPrestacao"))))),
        };

        AddPartySection(
            sections,
            "Prestador",
            dps?.Element(ns + "prest"),
            ns);
        AddPartySection(
            sections,
            "Tomador",
            dps?.Element(ns + "toma"),
            ns);

        if (serviceCode is not null)
        {
            sections.Add(
                new BusinessFilePreviewSection(
                    "Serviço prestado",
                    CompactFields(
                        new(
                            "Código de tributação nacional",
                            NationalNfseXmlBusinessFileHandler.Display(
                                NationalNfseXmlBusinessFileHandler.Value(
                                    serviceCode,
                                    ns + "cTribNac")),
                            true),
                        new(
                            "Código municipal",
                            NationalNfseXmlBusinessFileHandler.Display(
                                NationalNfseXmlBusinessFileHandler.Value(
                                    serviceCode,
                                    ns + "cTribMun"))),
                        new(
                            "NBS",
                            NationalNfseXmlBusinessFileHandler.Display(
                                NationalNfseXmlBusinessFileHandler.Value(
                                    serviceCode,
                                    ns + "cNBS"))),
                        new(
                            "Descrição tributária",
                            NationalNfseXmlBusinessFileHandler.Display(
                                NationalNfseXmlBusinessFileHandler.Value(
                                    information,
                                    ns + "xTribMun")
                                ?? NationalNfseXmlBusinessFileHandler.Value(
                                    information,
                                    ns + "xTribNac"),
                                maximumLength: 500)),
                        new(
                            "Descrição do serviço",
                            NationalNfseXmlBusinessFileHandler.Display(
                                NationalNfseXmlBusinessFileHandler.Value(
                                    serviceCode,
                                    ns + "xDescServ"),
                                maximumLength: 800)))));
        }

        var municipalTax = declaredValues?
            .Element(ns + "trib")?
            .Element(ns + "tribMun");
        if (municipalTax is not null || calculatedValues is not null)
        {
            sections.Add(
                new BusinessFilePreviewSection(
                    "Tributação municipal declarada",
                    CompactFields(
                        new(
                            "Tratamento do ISSQN",
                            IssqnTreatmentLabel(
                                NationalNfseXmlBusinessFileHandler.Value(
                                    municipalTax,
                                    ns + "tribISSQN"))),
                        new(
                            "Local de incidência",
                            NationalNfseXmlBusinessFileHandler.Display(
                                NationalNfseXmlBusinessFileHandler.Value(
                                    information,
                                    ns + "xLocIncid"))),
                        new(
                            "Base de cálculo",
                            NationalNfseXmlBusinessFileHandler.FormatMoney(
                                NationalNfseXmlBusinessFileHandler.Value(
                                    calculatedValues,
                                    ns + "vBC"))),
                        new(
                            "Alíquota aplicada",
                            FormatPercentage(
                                NationalNfseXmlBusinessFileHandler.Value(
                                    calculatedValues,
                                    ns + "pAliqAplic"))),
                        new(
                            "ISSQN",
                            NationalNfseXmlBusinessFileHandler.FormatMoney(
                                NationalNfseXmlBusinessFileHandler.Value(
                                    calculatedValues,
                                    ns + "vISSQN"))))));
        }

        var totalCibs = ibsCbs?.Element(ns + "totCIBS");
        sections.Add(
            new BusinessFilePreviewSection(
                "Totais declarados",
                CompactFields(
                    new(
                        "Valor do serviço",
                        NationalNfseXmlBusinessFileHandler.FormatMoney(
                            NationalNfseXmlBusinessFileHandler.Value(
                                declaredValues?.Element(ns + "vServPrest"),
                                ns + "vServ"))),
                    new(
                        "Retenções",
                        NationalNfseXmlBusinessFileHandler.FormatMoney(
                            NationalNfseXmlBusinessFileHandler.Value(
                                calculatedValues,
                                ns + "vTotalRet"))),
                    new(
                        "Valor líquido",
                        NationalNfseXmlBusinessFileHandler.FormatMoney(
                            NationalNfseXmlBusinessFileHandler.Value(
                                calculatedValues,
                                ns + "vLiq")),
                        true),
                    new(
                        "Total com IBS/CBS",
                        NationalNfseXmlBusinessFileHandler.FormatMoney(
                            NationalNfseXmlBusinessFileHandler.Value(
                                totalCibs,
                                ns + "vTotNF"))))));

        return new BusinessFilePreview(
            "NFS-e nacional",
            $"NFS-e nº {number}",
            $"Competência {competence} · processamento {processedAt}",
            Name,
            Version,
            sections,
            [],
            "Esta é uma visualização operacional dos dados declarados no XML do padrão nacional. A validação XSD aparece separadamente no resultado da análise; esta tela não substitui o DANFS-e, não valida a assinatura, não consulta o Ambiente de Dados Nacional e não altera o arquivo original.");
    }

    private static void AddPartySection(
        ICollection<BusinessFilePreviewSection> sections,
        string title,
        XElement? party,
        XNamespace ns)
    {
        if (party is null)
        {
            return;
        }

        var address = party.Element(ns + "end");
        var nationalAddress = address?.Element(ns + "endNac");
        var foreignAddress = address?.Element(ns + "endExt");
        var location = NationalNfseXmlBusinessFileHandler.Value(nationalAddress, ns + "cMun")
            ?? NationalNfseXmlBusinessFileHandler.Value(foreignAddress, ns + "xCidade");
        var street = string.Join(
            ", ",
            new[]
            {
                NationalNfseXmlBusinessFileHandler.Value(address, ns + "xLgr"),
                NationalNfseXmlBusinessFileHandler.Value(address, ns + "nro"),
                NationalNfseXmlBusinessFileHandler.Value(address, ns + "xCpl"),
                NationalNfseXmlBusinessFileHandler.Value(address, ns + "xBairro"),
            }.Where(value => !string.IsNullOrWhiteSpace(value)));
        var taxId = NationalNfseXmlBusinessFileHandler.Value(party, ns + "CNPJ")
            ?? NationalNfseXmlBusinessFileHandler.Value(party, ns + "CPF")
            ?? NationalNfseXmlBusinessFileHandler.Value(party, ns + "NIF");

        sections.Add(
            new BusinessFilePreviewSection(
                title,
                CompactFields(
                    new(
                        "Nome",
                        NationalNfseXmlBusinessFileHandler.Display(
                            NationalNfseXmlBusinessFileHandler.Value(
                                party,
                                ns + "xNome")),
                        true),
                    new(
                        "CNPJ/CPF/NIF",
                        NationalNfseXmlBusinessFileHandler.MaskIdentifier(taxId)),
                    new(
                        "Inscrição municipal",
                        NationalNfseXmlBusinessFileHandler.MaskIdentifier(
                            NationalNfseXmlBusinessFileHandler.Value(
                                party,
                                ns + "IM"))),
                    new(
                        "Município",
                        NationalNfseXmlBusinessFileHandler.Display(location)),
                    new(
                        "Endereço",
                        NationalNfseXmlBusinessFileHandler.Display(street)))));
    }

    private static IReadOnlyList<BusinessFilePreviewField> CompactFields(
        params BusinessFilePreviewField[] fields) =>
        fields.Where(field => field.Value is not ("Não informado" or "não informado" or "não informada"))
            .ToArray();

    private static string IssqnTreatmentLabel(string? value) => value switch
    {
        "1" => "Operação tributável",
        "2" => "Imunidade",
        "3" => "Exportação de serviço",
        "4" => "Não incidência",
        _ => NationalNfseXmlBusinessFileHandler.Display(value),
    };

    private static string FormatPercentage(string? value) =>
        decimal.TryParse(
            value,
            System.Globalization.NumberStyles.Number,
            System.Globalization.CultureInfo.InvariantCulture,
            out var percentage)
            ? $"{percentage.ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))}%"
            : NationalNfseXmlBusinessFileHandler.Display(value);
}
