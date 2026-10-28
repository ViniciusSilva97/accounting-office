using System.Text;
using System.Xml;
using AccountingOffice.Api;
using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Domain.BusinessFiles;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class MDFeXmlBusinessFileHandlerTests
{
    private const string ValidPreviewXml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <mdfeProc xmlns="http://www.portalfiscal.inf.br/mdfe" versao="3.00">
          <MDFe>
            <infMDFe Id="MDFe31261012345678000195580010000001231876543210" versao="3.00">
              <ide>
                <cUF>31</cUF><tpAmb>2</tpAmb><tpEmit>1</tpEmit><mod>58</mod><serie>1</serie><nMDF>123</nMDF>
                <modal>1</modal><dhEmi>2026-10-28T08:30:00-03:00</dhEmi><UFIni>MG</UFIni><UFFim>SP</UFFim>
                <infMunCarrega><cMunCarrega>3167202</cMunCarrega><xMunCarrega>Sete Lagoas</xMunCarrega></infMunCarrega>
                <infPercurso><UFPer>RJ</UFPer></infPercurso><dhIniViagem>2026-10-28T09:00:00-03:00</dhIniViagem>
              </ide>
              <emit>
                <CNPJ>12345678000195</CNPJ><IE>123456789</IE><xNome>Transportadora Fictícia Ltda.</xNome>
                <enderEmit><xMun>Sete Lagoas</xMun><UF>MG</UF></enderEmit>
              </emit>
              <infModal versaoModal="3.00">
                <rodo><veicTracao><placa>ABC1D23</placa><RNTRC>12345678</RNTRC><tara>5000</tara><capKG>15000</capKG><UF>MG</UF>
                  <condutor><xNome>Condutor Fictício</xNome><CPF>12345678901</CPF></condutor>
                </veicTracao></rodo>
              </infModal>
              <infDoc><infMunDescarga><cMunDescarga>3550308</cMunDescarga><xMunDescarga>São Paulo</xMunDescarga>
                <infCTe><chCTe>31261098765432000100570010000004561876543210</chCTe></infCTe>
                <infNFe><chNFe>31261098765432000100550010000004561876543210</chNFe></infNFe>
              </infMunDescarga></infDoc>
              <tot><qCTe>1</qCTe><qNFe>1</qNFe><vCarga>5000.00</vCarga><cUnid>01</cUnid><qCarga>125.5000</qCarga></tot>
            </infMDFe>
          </MDFe>
          <protMDFe versao="3.00"><infProt><nProt>931260000000001</nProt><dhRecbto>2026-10-28T08:31:00-03:00</dhRecbto><cStat>100</cStat><xMotivo>Autorizado para teste</xMotivo></infProt></protMDFe>
        </mdfeProc>
        """;

    [Fact]
    public async Task Mdfe_is_detected_and_analyzed_with_masked_identifiers()
    {
        var handler = new MDFeXmlBusinessFileHandler();
        var bytes = Encoding.UTF8.GetBytes(ValidPreviewXml);
        var probe = new BusinessFileProbe("manifesto.dat", "application/octet-stream", bytes.Length, bytes);

        Assert.True(handler.CanHandle(probe));
        var detection = await handler.DetectAsync(probe, CancellationToken.None);
        Assert.Equal("MDF-e", detection.Format);
        Assert.Equal("3.00", detection.LayoutVersion);
        Assert.Equal(0.99m, detection.Confidence);

        await using var content = new MemoryStream(bytes);
        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
            CancellationToken.None);
        var codes = result.Findings.Select(finding => finding.Code).ToArray();

        Assert.Contains("MDFE_DOCUMENT_IDENTIFIED", codes);
        Assert.Contains("MDFE_LAYOUT_RECOGNIZED", codes);
        Assert.Contains("MDFE_ACCESS_KEY_IDENTIFIED", codes);
        Assert.Contains("MDFE_ISSUER_IDENTIFIED", codes);
        Assert.Contains("MDFE_TOTALS_IDENTIFIED", codes);
        Assert.Contains("MDFE_PROTOCOL_IDENTIFIED", codes);
        Assert.Contains("MDFE_STRUCTURAL_INSPECTION_COMPLETED", codes);
        Assert.DoesNotContain(result.Findings, finding => finding.Message.Contains("12345678000195", StringComparison.Ordinal));

        var reference = Assert.Single(result.References!);
        Assert.Equal(BusinessFileReferenceHasher.MDFeAccessKeyScheme, reference.Scheme);
        Assert.Equal(BusinessFileReferenceRole.PrimaryDocument, reference.Role);
        Assert.Equal(64, reference.ValueHash.Length);
    }

    [Fact]
    public async Task Preview_organizes_route_vehicle_totals_and_related_documents()
    {
        var builder = new MDFeXmlBusinessFilePreviewBuilder();
        var bytes = Encoding.UTF8.GetBytes(ValidPreviewXml);
        await using var content = new MemoryStream(bytes);

        var preview = await builder.BuildAsync(
            new BusinessFilePreviewInput("mdfe.xml", "application/xml", content),
            CancellationToken.None);

        Assert.Equal("MDF-e", preview.DocumentType);
        Assert.Equal("MDF-e nº 123", preview.Title);
        Assert.Equal("mdfe", preview.PrintVariant);
        Assert.Contains("28/10/2026 às 08:30", preview.Subtitle, StringComparison.Ordinal);

        var route = Assert.Single(preview.Sections, section => section.Title == "Percurso declarado");
        Assert.Contains(route.Fields, field => field.Label == "UFs do percurso" && field.Value == "RJ");
        var vehicle = Assert.Single(preview.Sections, section => section.Title == "Veículo de tração");
        Assert.DoesNotContain(vehicle.Fields, field => field.Value == "ABC1D23");
        var documents = Assert.Single(preview.Tables, table => table.Title == "Documentos fiscais relacionados");
        Assert.Equal(2, documents.Rows.Count);
        Assert.All(documents.Rows, row => Assert.DoesNotContain("31261098765432000100", row[1], StringComparison.Ordinal));
        Assert.Contains("não substitui o DAMDFE", preview.Disclaimer, StringComparison.Ordinal);

        var snapshot = new BusinessFileSnapshot(
            Guid.NewGuid(), Guid.NewGuid(), "mdfe.xml", "application/xml", bytes.Length,
            new string('d', 64), BusinessFileStatus.Completed, "MDF-e", "3.00",
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, []);
        Assert.True(BusinessFilePresentation.HasSemanticPreview(snapshot));
    }

    [Fact]
    public async Task Unsupported_model_is_explicit()
    {
        var xml = ValidPreviewXml.Replace("<mod>58</mod>", "<mod>99</mod>", StringComparison.Ordinal);
        var bytes = Encoding.UTF8.GetBytes(xml);
        var handler = new MDFeXmlBusinessFileHandler();
        var probe = new BusinessFileProbe("outro.xml", "application/xml", bytes.Length, bytes);

        var detection = await handler.DetectAsync(probe, CancellationToken.None);
        Assert.Equal("MDF-e (modelo não suportado)", detection.Format);

        await using var content = new MemoryStream(bytes);
        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
            CancellationToken.None);
        Assert.Contains(result.Findings, finding => finding.Code == "MDFE_MODEL_UNSUPPORTED");
    }

    [Fact]
    public async Task Handler_and_preview_reject_dtd_and_external_entities()
    {
        const string xml = """
            <!DOCTYPE MDFe [<!ENTITY secret SYSTEM "file:///etc/passwd">]>
            <MDFe xmlns="http://www.portalfiscal.inf.br/mdfe"><infMDFe versao="3.00"><ide><mod>58</mod></ide><x>&secret;</x></infMDFe></MDFe>
            """;
        var bytes = Encoding.UTF8.GetBytes(xml);
        var probe = new BusinessFileProbe("malicioso.xml", "application/xml", bytes.Length, bytes);
        var handler = new MDFeXmlBusinessFileHandler();

        Assert.True(handler.CanHandle(probe));
        await Assert.ThrowsAsync<XmlException>(() => handler.DetectAsync(probe, CancellationToken.None));

        var builder = new MDFeXmlBusinessFilePreviewBuilder();
        await using var content = new MemoryStream(bytes);
        await Assert.ThrowsAsync<XmlException>(() => builder.BuildAsync(
            new BusinessFilePreviewInput("malicioso.xml", "application/xml", content),
            CancellationToken.None));
    }

    [Fact]
    public void Handler_catalog_prefers_mdfe_over_generic_xml()
    {
        var bytes = Encoding.UTF8.GetBytes(ValidPreviewXml);
        var probe = new BusinessFileProbe("mdfe.xml", "application/xml", bytes.Length, bytes);
        var catalog = new BusinessFileHandlerCatalog(
            [new GenericXmlBusinessFileHandler(), new NFeXmlBusinessFileHandler(), new MDFeXmlBusinessFileHandler()]);

        Assert.IsType<MDFeXmlBusinessFileHandler>(catalog.Resolve(probe));
    }
}
