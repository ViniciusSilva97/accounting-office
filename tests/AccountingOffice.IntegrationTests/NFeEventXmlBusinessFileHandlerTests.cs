using System.Text;
using System.Xml;
using AccountingOffice.Api;
using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Domain.BusinessFiles;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class NFeEventXmlBusinessFileHandlerTests
{
    private const string CancellationEventXml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <procEventoNFe xmlns="http://www.portalfiscal.inf.br/nfe" versao="1.00">
          <evento versao="1.00">
            <infEvento Id="ID1101113126101234567800019555001000000123187654321001">
              <cOrgao>31</cOrgao>
              <tpAmb>2</tpAmb>
              <CNPJ>12345678000195</CNPJ>
              <chNFe>31261012345678000195550010000001231876543210</chNFe>
              <dhEvento>2026-10-22T14:20:00-03:00</dhEvento>
              <tpEvento>110111</tpEvento>
              <nSeqEvento>1</nSeqEvento>
              <verEvento>1.00</verEvento>
              <detEvento versao="1.00">
                <descEvento>Cancelamento</descEvento>
                <nProt>131260000000001</nProt>
                <xJust>Cancelamento fictício para teste do sistema.</xJust>
              </detEvento>
            </infEvento>
          </evento>
          <retEvento versao="1.00">
            <infEvento>
              <tpAmb>2</tpAmb>
              <cStat>135</cStat>
              <xMotivo>Evento registrado e vinculado ficticiamente</xMotivo>
              <dhRegEvento>2026-10-22T14:21:00-03:00</dhRegEvento>
              <nProt>131260000000002</nProt>
            </infEvento>
          </retEvento>
        </procEventoNFe>
        """;

    [Fact]
    public async Task Cancellation_event_is_detected_and_analyzed_with_masked_identifiers()
    {
        var handler = new NFeEventXmlBusinessFileHandler();
        var bytes = Encoding.UTF8.GetBytes(CancellationEventXml);
        var probe = new BusinessFileProbe(
            "evento-sem-extensao.dat",
            "application/octet-stream",
            bytes.Length,
            bytes);

        Assert.True(handler.CanHandle(probe));
        var detection = await handler.DetectAsync(probe, CancellationToken.None);
        Assert.Equal("Evento de cancelamento NF-e", detection.Format);
        Assert.Equal("1.00", detection.LayoutVersion);
        Assert.Equal(0.99m, detection.Confidence);

        await using var content = new MemoryStream(bytes);
        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
            CancellationToken.None);
        var codes = result.Findings.Select(finding => finding.Code).ToArray();

        Assert.Contains("NFE_EVENT_IDENTIFIED", codes);
        Assert.Contains("NFE_EVENT_ACCESS_KEY_IDENTIFIED", codes);
        Assert.Contains("NFE_EVENT_AUTHOR_IDENTIFIED", codes);
        Assert.Contains("NFE_EVENT_REASON_PRESENT", codes);
        Assert.Contains("NFE_EVENT_RESPONSE_IDENTIFIED", codes);
        Assert.Contains("NFE_EVENT_STRUCTURAL_INSPECTION_COMPLETED", codes);
        Assert.DoesNotContain("NFE_EVENT_LAYOUT_UNSUPPORTED", codes);

        Assert.DoesNotContain(
            result.Findings,
            finding => finding.Message.Contains(
                "31261012345678000195550010000001231876543210",
                StringComparison.Ordinal));
        Assert.DoesNotContain(
            result.Findings,
            finding => finding.Message.Contains("12345678000195", StringComparison.Ordinal));
        Assert.Contains(
            result.Findings,
            finding => finding.Message.Contains("3126…76543210", StringComparison.Ordinal));
        Assert.Contains(
            result.Findings,
            finding => finding.Message.Contains("**********0195", StringComparison.Ordinal));

        var reference = Assert.Single(result.References!);
        Assert.Equal(BusinessFileReferenceRole.RelatedDocument, reference.Role);
        Assert.Equal(BusinessFileReferenceHasher.NFeAccessKeyScheme, reference.Scheme);
        Assert.Equal(64, reference.ValueHash.Length);

        var snapshot = new BusinessFileSnapshot(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "cancelamento.xml",
            "application/xml",
            bytes.Length,
            new string('a', 64),
            BusinessFileStatus.Completed,
            detection.Format,
            detection.LayoutVersion,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow,
            []);
        Assert.True(BusinessFilePresentation.HasSemanticPreview(snapshot));
    }

    [Fact]
    public void Handler_catalog_prefers_nfe_event_over_generic_xml()
    {
        var bytes = Encoding.UTF8.GetBytes(CancellationEventXml);
        var probe = new BusinessFileProbe("evento.xml", "application/xml", bytes.Length, bytes);
        var catalog = new BusinessFileHandlerCatalog(
            [
                new GenericXmlBusinessFileHandler(),
                new NFeXmlBusinessFileHandler(),
                new NFeEventXmlBusinessFileHandler(),
            ]);

        Assert.IsType<NFeEventXmlBusinessFileHandler>(catalog.Resolve(probe));
    }

    [Fact]
    public async Task Preview_builder_creates_human_readable_cancellation_view()
    {
        var builder = new NFeEventXmlBusinessFilePreviewBuilder();
        var bytes = Encoding.UTF8.GetBytes(CancellationEventXml);
        await using var content = new MemoryStream(bytes);

        var preview = await builder.BuildAsync(
            new BusinessFilePreviewInput("cancelamento.xml", "application/xml", content),
            CancellationToken.None);

        Assert.Equal("Evento de cancelamento NF-e", preview.DocumentType);
        Assert.Equal("Evento de cancelamento NF-e", preview.Title);
        Assert.Contains("22/10/2026 às 14:20", preview.Subtitle, StringComparison.Ordinal);

        var identification = Assert.Single(
            preview.Sections,
            section => section.Title == "Identificação do evento");
        Assert.Contains(
            identification.Fields,
            field => field.Label == "Ambiente declarado" && field.Value == "Homologação");
        Assert.Contains(
            identification.Fields,
            field => field.Label == "Órgão" && field.Value == "Minas Gerais (MG)");

        var relatedInvoice = Assert.Single(
            preview.Sections,
            section => section.Title == "NF-e relacionada");
        Assert.Contains(
            relatedInvoice.Fields,
            field => field.Label == "Chave de acesso" && field.Value == "3126…76543210");

        var author = Assert.Single(
            preview.Sections,
            section => section.Title == "Autor do evento");
        Assert.Contains(
            author.Fields,
            field => field.Value == "**********0195");

        var details = Assert.Single(
            preview.Sections,
            section => section.Title == "Detalhes declarados");
        Assert.Contains(
            details.Fields,
            field => field.Label == "Justificativa"
                && field.Value.Contains("fictício", StringComparison.Ordinal));

        var response = Assert.Single(
            preview.Sections,
            section => section.Title == "Retorno informado no arquivo");
        Assert.Contains(
            response.Fields,
            field => field.Label == "Código" && field.Value == "135");
        Assert.Contains("não transmite", preview.Disclaimer, StringComparison.Ordinal);
        Assert.Empty(preview.Tables);
    }

    [Fact]
    public async Task Preview_and_handler_reject_dtd_and_external_entities()
    {
        const string xml = """
            <!DOCTYPE evento [<!ENTITY secret SYSTEM "file:///etc/passwd">]>
            <evento xmlns="http://www.portalfiscal.inf.br/nfe" versao="1.00">
              <infEvento><tpEvento>110111</tpEvento><x>&secret;</x></infEvento>
            </evento>
            """;
        var bytes = Encoding.UTF8.GetBytes(xml);
        var probe = new BusinessFileProbe("malicioso.xml", "application/xml", bytes.Length, bytes);
        var handler = new NFeEventXmlBusinessFileHandler();

        Assert.True(handler.CanHandle(probe));
        await Assert.ThrowsAsync<XmlException>(
            () => handler.DetectAsync(probe, CancellationToken.None));

        var builder = new NFeEventXmlBusinessFilePreviewBuilder();
        await using var content = new MemoryStream(bytes);
        await Assert.ThrowsAsync<XmlException>(
            () => builder.BuildAsync(
                new BusinessFilePreviewInput("malicioso.xml", "application/xml", content),
                CancellationToken.None));
    }
}
