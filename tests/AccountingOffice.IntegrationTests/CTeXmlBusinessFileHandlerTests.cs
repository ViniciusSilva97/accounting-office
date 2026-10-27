using System.Text;
using System.Xml;
using AccountingOffice.Api;
using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Domain.BusinessFiles;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class CTeXmlBusinessFileHandlerTests
{
    private const string PreviewCteXml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <cteProc xmlns="http://www.portalfiscal.inf.br/cte" versao="4.00">
          <CTe>
            <infCte Id="CTe31261012345678000195570010000001231876543210" versao="4.00">
              <ide>
                <cUF>31</cUF><CFOP>5353</CFOP><natOp>Prestação fictícia de transporte</natOp>
                <mod>57</mod><serie>1</serie><nCT>123</nCT>
                <dhEmi>2026-10-27T10:30:00-03:00</dhEmi><tpAmb>2</tpAmb><tpServ>0</tpServ>
                <modal>01</modal><xMunEnv>Sete Lagoas</xMunEnv><UFEnv>MG</UFEnv>
                <xMunIni>Sete Lagoas</xMunIni><UFIni>MG</UFIni>
                <xMunFim>Belo Horizonte</xMunFim><UFFim>MG</UFFim>
              </ide>
              <emit>
                <CNPJ>12345678000195</CNPJ><IE>123456789</IE>
                <xNome>Transportadora Fictícia Ltda.</xNome>
                <enderEmit><xLgr>Rua de Teste</xLgr><nro>100</nro><xMun>Sete Lagoas</xMun><UF>MG</UF></enderEmit>
              </emit>
              <rem><CNPJ>98765432000100</CNPJ><xNome>Remetente Fictício Ltda.</xNome></rem>
              <dest><CNPJ>11223344000155</CNPJ><xNome>Destinatário Fictício Ltda.</xNome></dest>
              <vPrest>
                <vTPrest>250.00</vTPrest><vRec>250.00</vRec>
                <Comp><xNome>Frete peso</xNome><vComp>230.00</vComp></Comp>
                <Comp><xNome>Pedágio</xNome><vComp>20.00</vComp></Comp>
              </vPrest>
              <imp><ICMS><ICMS00><CST>00</CST><vBC>250.00</vBC><pICMS>12.00</pICMS><vICMS>30.00</vICMS></ICMS00></ICMS><vTotTrib>30.00</vTotTrib></imp>
              <infCTeNorm>
                <infCarga>
                  <vCarga>5000.00</vCarga><proPred>Periféricos fictícios</proPred>
                  <infQ><cUnid>01</cUnid><tpMed>PESO BRUTO</tpMed><qCarga>125.5000</qCarga></infQ>
                </infCarga>
                <infDoc><infNFe><chave>31261098765432000100550010000004561876543210</chave></infNFe></infDoc>
              </infCTeNorm>
            </infCte>
          </CTe>
          <protCTe versao="4.00">
            <infProt><tpAmb>2</tpAmb><nProt>131260000000001</nProt><dhRecbto>2026-10-27T10:31:00-03:00</dhRecbto><cStat>100</cStat><xMotivo>Autorizado para teste</xMotivo></infProt>
          </protCTe>
        </cteProc>
        """;

    private static readonly string ValidCteXml = File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "Samples", "sample-cte-4.00.xml"));

    [Fact]
    public async Task Cte_is_detected_and_analyzed_with_masked_identifiers()
    {
        var handler = new CTeXmlBusinessFileHandler();
        var bytes = Encoding.UTF8.GetBytes(ValidCteXml);
        var probe = new BusinessFileProbe("transporte.dat", "application/octet-stream", bytes.Length, bytes);

        Assert.True(handler.CanHandle(probe));
        var detection = await handler.DetectAsync(probe, CancellationToken.None);
        Assert.Equal("CT-e", detection.Format);
        Assert.Equal("4.00", detection.LayoutVersion);
        Assert.Equal(0.99m, detection.Confidence);

        await using var content = new MemoryStream(bytes);
        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
            CancellationToken.None);
        var codes = result.Findings.Select(finding => finding.Code).ToArray();

        Assert.Contains("CTE_DOCUMENT_IDENTIFIED", codes);
        Assert.Contains("CTE_XSD_VALID", codes);
        Assert.DoesNotContain("CTE_XSD_INVALID", codes);
        Assert.Contains("CTE_ACCESS_KEY_IDENTIFIED", codes);
        Assert.Contains("CTE_ISSUER_IDENTIFIED", codes);
        Assert.Contains("CTE_SENDER_IDENTIFIED", codes);
        Assert.Contains("CTE_RECIPIENT_IDENTIFIED", codes);
        Assert.Contains("CTE_TOTALS_IDENTIFIED", codes);
        Assert.Contains("CTE_PROTOCOL_IDENTIFIED", codes);
        Assert.Contains("CTE_STRUCTURAL_INSPECTION_COMPLETED", codes);
        Assert.DoesNotContain(result.Findings, finding => finding.Message.Contains("12345678000195", StringComparison.Ordinal));
        Assert.Contains(result.Findings, finding => finding.Message.Contains("**********0195", StringComparison.Ordinal));

        var reference = Assert.Single(result.References!);
        Assert.Equal(BusinessFileReferenceHasher.CTeAccessKeyScheme, reference.Scheme);
        Assert.Equal(BusinessFileReferenceRole.PrimaryDocument, reference.Role);
        Assert.Equal(64, reference.ValueHash.Length);

        var xsd = Assert.Single(result.Findings, finding => finding.Code == "CTE_XSD_VALID");
        Assert.Contains("PL_CTe_400_NT2026.004_RTC_1.00", xsd.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Preview_organizes_transport_data_and_masks_related_keys()
    {
        var builder = new CTeXmlBusinessFilePreviewBuilder();
        var bytes = Encoding.UTF8.GetBytes(ValidCteXml);
        await using var content = new MemoryStream(bytes);

        var preview = await builder.BuildAsync(
            new BusinessFilePreviewInput("cte.xml", "application/xml", content),
            CancellationToken.None);

        Assert.Equal("CT-e", preview.DocumentType);
        Assert.Equal("CT-e nº 123", preview.Title);
        Assert.Equal("cte", preview.PrintVariant);
        Assert.Contains("27/10/2026 às 10:30", preview.Subtitle, StringComparison.Ordinal);

        var identification = Assert.Single(preview.Sections, section => section.Title == "Identificação");
        Assert.Contains(identification.Fields, field => field.Label == "Modal" && field.Value == "Rodoviário");
        Assert.DoesNotContain(identification.Fields, field => field.Value.Contains("31261012345678000195570010000001231876543210", StringComparison.Ordinal));

        var cargo = Assert.Single(preview.Sections, section => section.Title == "Carga declarada");
        Assert.Contains(cargo.Fields, field => field.Label == "Valor da carga" && field.Value == "R$ 5.000,00");

        var documents = Assert.Single(preview.Tables, table => table.Title == "Documentos fiscais relacionados");
        Assert.Equal("3126…76543210", Assert.Single(documents.Rows)[1]);
        Assert.Contains("não substitui o DACTE", preview.Disclaimer, StringComparison.Ordinal);

        var snapshot = new BusinessFileSnapshot(
            Guid.NewGuid(), Guid.NewGuid(), "cte.xml", "application/xml", bytes.Length,
            new string('c', 64), BusinessFileStatus.Completed, "CT-e", "4.00",
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, []);
        Assert.True(BusinessFilePresentation.HasSemanticPreview(snapshot));
    }

    [Fact]
    public async Task Structurally_invalid_cte_reports_sanitized_xsd_error()
    {
        const string confidentialValue = "SEGREDO-NAO-DEVE-APARECER";
        var xml = PreviewCteXml.Replace(
            "<vTPrest>250.00</vTPrest>",
            $"<campoInvalido>{confidentialValue}</campoInvalido>",
            StringComparison.Ordinal);
        var bytes = Encoding.UTF8.GetBytes(xml);
        var handler = new CTeXmlBusinessFileHandler();
        var detection = new BusinessFileDetection("CT-e", "4.00", 0.99m, "teste");
        await using var content = new MemoryStream(bytes);

        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
            CancellationToken.None);

        var finding = Assert.Single(result.Findings, item => item.Code == "CTE_XSD_INVALID");
        Assert.Equal(BusinessFileFindingSeverity.Error, finding.Severity);
        Assert.Contains("PL_CTe_400_NT2026.004_RTC_1.00", finding.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(confidentialValue, finding.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("campoInvalido", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unsupported_model_is_explicit_and_does_not_become_regular_cte()
    {
        var xml = ValidCteXml.Replace("<mod>57</mod>", "<mod>67</mod>", StringComparison.Ordinal);
        var bytes = Encoding.UTF8.GetBytes(xml);
        var handler = new CTeXmlBusinessFileHandler();
        var probe = new BusinessFileProbe("cte-os.xml", "application/xml", bytes.Length, bytes);

        var detection = await handler.DetectAsync(probe, CancellationToken.None);
        Assert.Equal("CT-e (modelo não suportado)", detection.Format);

        await using var content = new MemoryStream(bytes);
        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
            CancellationToken.None);
        Assert.Contains(result.Findings, finding => finding.Code == "CTE_MODEL_UNSUPPORTED");
    }

    [Fact]
    public async Task Handler_and_preview_reject_dtd_and_external_entities()
    {
        const string xml = """
            <!DOCTYPE CTe [<!ENTITY secret SYSTEM "file:///etc/passwd">]>
            <CTe xmlns="http://www.portalfiscal.inf.br/cte"><infCte versao="4.00"><ide><mod>57</mod></ide><x>&secret;</x></infCte></CTe>
            """;
        var bytes = Encoding.UTF8.GetBytes(xml);
        var probe = new BusinessFileProbe("malicioso.xml", "application/xml", bytes.Length, bytes);
        var handler = new CTeXmlBusinessFileHandler();

        Assert.True(handler.CanHandle(probe));
        await Assert.ThrowsAsync<XmlException>(() => handler.DetectAsync(probe, CancellationToken.None));

        var builder = new CTeXmlBusinessFilePreviewBuilder();
        await using var content = new MemoryStream(bytes);
        await Assert.ThrowsAsync<XmlException>(() => builder.BuildAsync(
            new BusinessFilePreviewInput("malicioso.xml", "application/xml", content),
            CancellationToken.None));
    }

    [Fact]
    public void Handler_catalog_prefers_cte_over_generic_xml()
    {
        var bytes = Encoding.UTF8.GetBytes(ValidCteXml);
        var probe = new BusinessFileProbe("cte.xml", "application/xml", bytes.Length, bytes);
        var catalog = new BusinessFileHandlerCatalog(
            [new GenericXmlBusinessFileHandler(), new NFeXmlBusinessFileHandler(), new CTeXmlBusinessFileHandler()]);

        Assert.IsType<CTeXmlBusinessFileHandler>(catalog.Resolve(probe));
    }
}
