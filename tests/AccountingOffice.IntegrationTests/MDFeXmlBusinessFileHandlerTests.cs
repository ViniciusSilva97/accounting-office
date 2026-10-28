using System.Text;
using System.Xml;
using AccountingOffice.Api;
using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Domain.BusinessFiles;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class MDFeXmlBusinessFileHandlerTests
{
    private static readonly string ValidMdfeXml = File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "Samples", "sample-mdfe-3.00.xml"));

    [Fact]
    public async Task Mdfe_is_detected_and_analyzed_with_masked_identifiers()
    {
        var handler = new MDFeXmlBusinessFileHandler();
        var bytes = Encoding.UTF8.GetBytes(ValidMdfeXml);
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
        Assert.Contains("MDFE_XSD_VALID", codes);
        Assert.DoesNotContain("MDFE_XSD_INVALID", codes);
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

        var xsd = Assert.Single(result.Findings, finding => finding.Code == "MDFE_XSD_VALID");
        Assert.Contains("PL_MDFe_300b_NT012025_1.03", xsd.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Preview_organizes_route_vehicle_totals_and_related_documents()
    {
        var builder = new MDFeXmlBusinessFilePreviewBuilder();
        var bytes = Encoding.UTF8.GetBytes(ValidMdfeXml);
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
        var xml = ValidMdfeXml.Replace("<mod>58</mod>", "<mod>99</mod>", StringComparison.Ordinal);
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
    public async Task Structurally_invalid_mdfe_reports_sanitized_xsd_error()
    {
        const string confidentialValue = "SEGREDO-NAO-DEVE-APARECER";
        var xml = ValidMdfeXml.Replace(
            "<vCarga>5000.00</vCarga>",
            $"<campoInvalido>{confidentialValue}</campoInvalido>",
            StringComparison.Ordinal);
        var bytes = Encoding.UTF8.GetBytes(xml);
        var handler = new MDFeXmlBusinessFileHandler();
        var detection = new BusinessFileDetection("MDF-e", "3.00", 0.99m, "teste");
        await using var content = new MemoryStream(bytes);

        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
            CancellationToken.None);

        var finding = Assert.Single(result.Findings, item => item.Code == "MDFE_XSD_INVALID");
        Assert.Equal(BusinessFileFindingSeverity.Error, finding.Severity);
        Assert.Contains("PL_MDFe_300b_NT012025_1.03", finding.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(confidentialValue, finding.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("campoInvalido", finding.Message, StringComparison.Ordinal);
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
        var bytes = Encoding.UTF8.GetBytes(ValidMdfeXml);
        var probe = new BusinessFileProbe("mdfe.xml", "application/xml", bytes.Length, bytes);
        var catalog = new BusinessFileHandlerCatalog(
            [new GenericXmlBusinessFileHandler(), new NFeXmlBusinessFileHandler(), new MDFeXmlBusinessFileHandler()]);

        Assert.IsType<MDFeXmlBusinessFileHandler>(catalog.Resolve(probe));
    }
}
