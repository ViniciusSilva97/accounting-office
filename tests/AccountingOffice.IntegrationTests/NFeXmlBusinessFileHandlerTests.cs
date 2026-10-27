using System.Text;
using System.Xml;
using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Domain.BusinessFiles;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class NFeXmlBusinessFileHandlerTests
{
    private static readonly string ValidNFeXml = File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "Samples", "sample-nfe-4.00.xml"));

    private const string PreviewNFeXml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <nfeProc xmlns="http://www.portalfiscal.inf.br/nfe" versao="4.00">
          <NFe>
            <infNFe Id="NFe31261012345678000195550010000001231876543210" versao="4.00">
              <ide>
                <natOp>Venda fictícia</natOp>
                <mod>55</mod>
                <serie>1</serie>
                <nNF>123</nNF>
                <dhEmi>2026-10-21T10:30:00-03:00</dhEmi>
                <tpAmb>2</tpAmb>
                <finNFe>1</finNFe>
              </ide>
              <emit>
                <CNPJ>12345678000195</CNPJ>
                <xNome>Empresa Emitente Fictícia Ltda.</xNome>
                <enderEmit>
                  <xLgr>Rua de Teste</xLgr>
                  <nro>100</nro>
                  <xMun>Belo Horizonte</xMun>
                  <UF>MG</UF>
                </enderEmit>
              </emit>
              <dest>
                <CNPJ>98765432000100</CNPJ>
                <xNome>Cliente Destinatário Fictício Ltda.</xNome>
              </dest>
              <det nItem="1">
                <prod>
                  <cProd>TESTE-001</cProd>
                  <xProd>Produto fictício</xProd>
                  <NCM>00000000</NCM>
                  <CFOP>5102</CFOP>
                  <uCom>UN</uCom>
                  <qCom>2.0000</qCom>
                  <vUnCom>50.00</vUnCom>
                  <vProd>100.00</vProd>
                </prod>
              </det>
              <total>
                <ICMSTot>
                  <vProd>100.00</vProd>
                  <vNF>100.00</vNF>
                </ICMSTot>
              </total>
              <pag>
                <detPag><tPag>17</tPag><vPag>100.00</vPag></detPag>
              </pag>
            </infNFe>
          </NFe>
          <protNFe versao="4.00">
            <infProt>
              <nProt>131260000000001</nProt>
              <cStat>100</cStat>
              <xMotivo>Autorização fictícia</xMotivo>
            </infProt>
          </protNFe>
        </nfeProc>
        """;

    [Fact]
    public async Task Nfe_is_detected_by_content_and_exposes_masked_operational_findings()
    {
        var handler = new NFeXmlBusinessFileHandler();
        var bytes = Encoding.UTF8.GetBytes(ValidNFeXml);
        var probe = new BusinessFileProbe(
            "arquivo-sem-extensao.dat",
            "application/octet-stream",
            bytes.Length,
            bytes);

        Assert.True(handler.CanHandle(probe));
        var detection = await handler.DetectAsync(probe, CancellationToken.None);
        Assert.Equal("NF-e", detection.Format);
        Assert.Equal("4.00", detection.LayoutVersion);
        Assert.Equal(0.99m, detection.Confidence);

        await using var content = new MemoryStream(bytes);
        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
            CancellationToken.None);
        var codes = result.Findings.Select(finding => finding.Code).ToArray();

        Assert.Contains("NFE_DOCUMENT_IDENTIFIED", codes);
        Assert.Contains("NFE_ACCESS_KEY_IDENTIFIED", codes);
        Assert.Contains("NFE_ISSUER_IDENTIFIED", codes);
        Assert.Contains("NFE_RECIPIENT_IDENTIFIED", codes);
        Assert.Contains("NFE_TOTALS_IDENTIFIED", codes);
        Assert.Contains("NFE_PROTOCOL_IDENTIFIED", codes);
        Assert.Contains("NFE_XSD_VALID", codes);
        Assert.DoesNotContain("NFE_XSD_INVALID", codes);
        Assert.Contains("NFE_STRUCTURAL_INSPECTION_COMPLETED", codes);
        Assert.DoesNotContain("NFE_LAYOUT_UNSUPPORTED", codes);

        var document = Assert.Single(
            result.Findings,
            finding => finding.Code == "NFE_DOCUMENT_IDENTIFIED");
        Assert.Contains("21/10/2026 às 10:30", document.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(
            "2026-10-21T10:30:00-03:00",
            document.Message,
            StringComparison.Ordinal);

        var xsd = Assert.Single(
            result.Findings,
            finding => finding.Code == "NFE_XSD_VALID");
        Assert.Contains("PL_010f_v1.04", xsd.Message, StringComparison.Ordinal);

        var issuer = Assert.Single(
            result.Findings,
            finding => finding.Code == "NFE_ISSUER_IDENTIFIED");
        Assert.DoesNotContain("12345678000195", issuer.Message, StringComparison.Ordinal);
        Assert.Contains("**********0195", issuer.Message, StringComparison.Ordinal);

        var key = Assert.Single(
            result.Findings,
            finding => finding.Code == "NFE_ACCESS_KEY_IDENTIFIED");
        Assert.DoesNotContain(
            "31261012345678000195550010000001231876543210",
            key.Message,
            StringComparison.Ordinal);
        Assert.Contains("3126…76543210", key.Message, StringComparison.Ordinal);

        var reference = Assert.Single(result.References!);
        Assert.Equal(BusinessFileReferenceRole.PrimaryDocument, reference.Role);
        Assert.Equal(BusinessFileReferenceHasher.NFeAccessKeyScheme, reference.Scheme);
        Assert.Equal(64, reference.ValueHash.Length);
        Assert.DoesNotContain(
            "31261012345678000195550010000001231876543210",
            reference.ValueHash,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nfce_model_is_distinguished_from_nfe()
    {
        const string xml = """
            <NFe xmlns="http://www.portalfiscal.inf.br/nfe">
              <infNFe Id="NFe31261012345678000195650010000000011876543210" versao="4.00">
                <ide><mod>65</mod><serie>1</serie><nNF>1</nNF></ide>
              </infNFe>
            </NFe>
            """;
        var handler = new NFeXmlBusinessFileHandler();
        var bytes = Encoding.UTF8.GetBytes(xml);
        var probe = new BusinessFileProbe("cupom.xml", "application/xml", bytes.Length, bytes);

        var detection = await handler.DetectAsync(probe, CancellationToken.None);

        Assert.Equal("NFC-e", detection.Format);
        Assert.Equal("4.00", detection.LayoutVersion);
    }

    [Fact]
    public async Task Unsupported_layout_becomes_structured_finding()
    {
        const string xml = """
            <NFe xmlns="http://www.portalfiscal.inf.br/nfe">
              <infNFe Id="NFe31261012345678000195550010000000011876543210" versao="3.10">
                <ide><mod>55</mod><serie>1</serie><nNF>1</nNF></ide>
              </infNFe>
            </NFe>
            """;
        var handler = new NFeXmlBusinessFileHandler();
        var bytes = Encoding.UTF8.GetBytes(xml);
        var probe = new BusinessFileProbe("antiga.xml", "application/xml", bytes.Length, bytes);
        var detection = await handler.DetectAsync(probe, CancellationToken.None);
        await using var content = new MemoryStream(bytes);

        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
            CancellationToken.None);

        var finding = Assert.Single(
            result.Findings,
            item => item.Code == "NFE_LAYOUT_UNSUPPORTED");
        Assert.Equal(BusinessFileFindingSeverity.Error, finding.Severity);
        Assert.Contains("3.10", finding.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(
            result.Findings,
            item => item.Code is "NFE_XSD_VALID" or "NFE_XSD_INVALID");
    }

    [Fact]
    public async Task Invalid_4_00_structure_becomes_sanitized_xsd_finding()
    {
        const string confidentialValue = "SEGREDO-NAO-DEVE-APARECER";
        var xml = $$"""
            <NFe xmlns="http://www.portalfiscal.inf.br/nfe">
              <infNFe Id="NFe31261012345678000195550010000000011876543210" versao="4.00">
                <ide><mod>55</mod><serie>1</serie><nNF>1</nNF></ide>
                <emit><xNome>{{confidentialValue}}</xNome></emit>
              </infNFe>
            </NFe>
            """;
        var handler = new NFeXmlBusinessFileHandler();
        var bytes = Encoding.UTF8.GetBytes(xml);
        var probe = new BusinessFileProbe("incompleta.xml", "application/xml", bytes.Length, bytes);
        var detection = await handler.DetectAsync(probe, CancellationToken.None);
        await using var content = new MemoryStream(bytes);

        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
            CancellationToken.None);

        var finding = Assert.Single(
            result.Findings,
            item => item.Code == "NFE_XSD_INVALID");
        Assert.Equal(BusinessFileFindingSeverity.Error, finding.Severity);
        Assert.Contains("schema oficial", finding.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(confidentialValue, finding.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("<emit>", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Dtd_and_external_entity_are_rejected()
    {
        const string xml = """
            <!DOCTYPE NFe [<!ENTITY secret SYSTEM "file:///etc/passwd">]>
            <NFe xmlns="http://www.portalfiscal.inf.br/nfe">
              <infNFe versao="4.00"><ide><mod>55</mod></ide></infNFe>
              <x>&secret;</x>
            </NFe>
            """;
        var handler = new NFeXmlBusinessFileHandler();
        var bytes = Encoding.UTF8.GetBytes(xml);
        var probe = new BusinessFileProbe("malicioso.xml", "application/xml", bytes.Length, bytes);

        Assert.True(handler.CanHandle(probe));
        await Assert.ThrowsAsync<XmlException>(
            () => handler.DetectAsync(probe, CancellationToken.None));
    }

    [Fact]
    public void Catalog_prefers_nfe_handler_over_generic_xml()
    {
        var bytes = Encoding.UTF8.GetBytes(ValidNFeXml);
        var probe = new BusinessFileProbe("nota.xml", "application/xml", bytes.Length, bytes);
        var catalog = new BusinessFileHandlerCatalog(
            [
                new GenericXmlBusinessFileHandler(),
                new NFeXmlBusinessFileHandler(),
            ]);

        Assert.IsType<NFeXmlBusinessFileHandler>(catalog.Resolve(probe));
    }

    [Fact]
    public async Task Preview_builder_creates_a_human_readable_document_without_exposing_identifiers()
    {
        var builder = new NFeXmlBusinessFilePreviewBuilder();
        var bytes = Encoding.UTF8.GetBytes(PreviewNFeXml);
        await using var content = new MemoryStream(bytes);

        var preview = await builder.BuildAsync(
            new BusinessFilePreviewInput("nota.xml", "application/xml", content),
            CancellationToken.None);

        Assert.Equal("NF-e", preview.DocumentType);
        Assert.Equal("NF-e nº 123", preview.Title);
        Assert.Equal("nfe", preview.PrintVariant);
        Assert.Contains("21/10/2026 às 10:30", preview.Subtitle, StringComparison.Ordinal);

        var identification = Assert.Single(
            preview.Sections,
            section => section.Title == "Identificação");
        var key = Assert.Single(
            identification.Fields,
            field => field.Label == "Chave de acesso");
        Assert.Equal("3126…76543210", key.Value);

        var issuer = Assert.Single(preview.Sections, section => section.Title == "Emitente");
        Assert.Contains(
            issuer.Fields,
            field => field.Label == "CNPJ/CPF" && field.Value == "**********0195");
        Assert.DoesNotContain(
            preview.Sections.SelectMany(section => section.Fields),
            field => field.Value.Contains("12345678000195", StringComparison.Ordinal));

        var products = Assert.Single(
            preview.Tables,
            table => table.Title == "Produtos e serviços");
        var product = Assert.Single(products.Rows);
        Assert.Contains("Produto fictício", product);
        Assert.Contains("R$ 100,00", product);

        var payments = Assert.Single(
            preview.Tables,
            table => table.Title == "Pagamento declarado");
        Assert.Contains("Pagamento instantâneo (PIX)", Assert.Single(payments.Rows));
        Assert.Contains("não valida autorização na SEFAZ", preview.Disclaimer);
    }

    [Fact]
    public async Task Preview_builder_rejects_dtd_and_external_entities()
    {
        const string xml = """
            <!DOCTYPE NFe [<!ENTITY secret SYSTEM "file:///etc/passwd">]>
            <NFe xmlns="http://www.portalfiscal.inf.br/nfe">
              <infNFe versao="4.00"><ide><mod>55</mod></ide></infNFe>
              <x>&secret;</x>
            </NFe>
            """;
        var builder = new NFeXmlBusinessFilePreviewBuilder();
        await using var content = new MemoryStream(Encoding.UTF8.GetBytes(xml));

        await Assert.ThrowsAsync<XmlException>(
            () => builder.BuildAsync(
                new BusinessFilePreviewInput("malicioso.xml", "application/xml", content),
                CancellationToken.None));
    }

    [Fact]
    public async Task Preview_handler_returns_null_when_no_builder_recognizes_the_file()
    {
        var handler = new BuildBusinessFilePreviewHandler(
            new BusinessFilePreviewBuilderCatalog(
                [new NFeXmlBusinessFilePreviewBuilder()]));
        await using var content = new MemoryStream(Encoding.UTF8.GetBytes("arquivo sem formato"));

        var result = await handler.HandleAsync(
            new BusinessFileDownload(content, "arquivo.txt", "text/plain"),
            CancellationToken.None);

        Assert.Null(result);
    }
}


