using System.Text;
using System.Xml;
using AccountingOffice.Api;
using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Domain.BusinessFiles;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class NationalNfseXmlBusinessFileHandlerTests
{
    private const string ValidNationalNfseXml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <NFSe xmlns="http://www.sped.fazenda.gov.br/nfse" versao="1.01">
          <infNFSe Id="NFS31672022212345678000195000000000100126101234567890">
            <xLocEmi>Sete Lagoas/MG</xLocEmi>
            <xLocPrestacao>Sete Lagoas/MG</xLocPrestacao>
            <nNFSe>1001</nNFSe>
            <cLocIncid>3167202</cLocIncid>
            <xLocIncid>Sete Lagoas/MG</xLocIncid>
            <xTribNac>Serviços fictícios de suporte em tecnologia</xTribNac>
            <verAplic>AccountingOffice</verAplic>
            <ambGer>2</ambGer>
            <tpEmis>1</tpEmis>
            <cStat>100</cStat>
            <dhProc>2026-10-24T11:30:00-03:00</dhProc>
            <nDFSe>1001</nDFSe>
            <emit>
              <CNPJ>12345678000195</CNPJ>
              <xNome>Prestador Fictício de Tecnologia Ltda.</xNome>
              <enderNac>
                <xLgr>Rua de Teste</xLgr><nro>100</nro><xBairro>Centro</xBairro>
                <cMun>3167202</cMun><UF>MG</UF><CEP>35700000</CEP>
              </enderNac>
            </emit>
            <valores>
              <vBC>1000.00</vBC><pAliqAplic>5.00</pAliqAplic>
              <vISSQN>50.00</vISSQN><vTotalRet>50.00</vTotalRet><vLiq>950.00</vLiq>
            </valores>
            <DPS versao="1.01">
              <infDPS Id="DPS316720221234567800019500001000000000000001">
                <tpAmb>2</tpAmb>
                <dhEmi>2026-10-24T11:29:00-03:00</dhEmi>
                <verAplic>AccountingOffice</verAplic>
                <serie>1</serie>
                <nDPS>1</nDPS>
                <dCompet>2026-10-01</dCompet>
                <tpEmit>1</tpEmit>
                <cLocEmi>3167202</cLocEmi>
                <prest>
                  <CNPJ>12345678000195</CNPJ>
                  <IM>123456789</IM>
                  <xNome>Prestador Fictício de Tecnologia Ltda.</xNome>
                  <regTrib><opSimpNac>1</opSimpNac><regEspTrib>0</regEspTrib></regTrib>
                </prest>
                <toma>
                  <CNPJ>98765432000100</CNPJ>
                  <xNome>Tomador Fictício de Serviços Ltda.</xNome>
                </toma>
                <serv>
                  <locPrest><cLocPrestacao>3167202</cLocPrestacao></locPrest>
                  <cServ>
                    <cTribNac>010101</cTribNac>
                    <cTribMun>001</cTribMun>
                    <xDescServ>Serviço fictício para validar a visualização.</xDescServ>
                    <cNBS>120013100</cNBS>
                  </cServ>
                </serv>
                <valores>
                  <vServPrest><vServ>1000.00</vServ></vServPrest>
                  <trib>
                    <tribMun><tribISSQN>1</tribISSQN><tpRetISSQN>1</tpRetISSQN></tribMun>
                    <totTrib><indTotTrib>0</indTotTrib></totTrib>
                  </trib>
                </valores>
              </infDPS>
            </DPS>
          </infNFSe>
          <Signature xmlns="http://www.w3.org/2000/09/xmldsig#">
            <SignedInfo>
              <CanonicalizationMethod Algorithm="http://www.w3.org/TR/2001/REC-xml-c14n-20010315"/>
              <SignatureMethod Algorithm="http://www.w3.org/2000/09/xmldsig#rsa-sha1"/>
              <Reference URI="#NFS31672022212345678000195000000000100126101234567890">
                <DigestMethod Algorithm="http://www.w3.org/2000/09/xmldsig#sha1"/>
                <DigestValue>AA==</DigestValue>
              </Reference>
            </SignedInfo>
            <SignatureValue>AA==</SignatureValue>
          </Signature>
        </NFSe>
        """;

    [Fact]
    public async Task National_nfse_is_detected_and_analyzed_with_masked_identifiers()
    {
        var handler = new NationalNfseXmlBusinessFileHandler();
        var bytes = Encoding.UTF8.GetBytes(ValidNationalNfseXml);
        var probe = new BusinessFileProbe(
            "servico-sem-extensao.dat",
            "application/octet-stream",
            bytes.Length,
            bytes);

        Assert.True(handler.CanHandle(probe));
        var detection = await handler.DetectAsync(probe, CancellationToken.None);
        Assert.Equal("NFS-e nacional", detection.Format);
        Assert.Equal("1.01", detection.LayoutVersion);
        Assert.Equal(0.99m, detection.Confidence);

        await using var content = new MemoryStream(bytes);
        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
            CancellationToken.None);
        var codes = result.Findings.Select(finding => finding.Code).ToArray();

        Assert.Contains("NFSE_DOCUMENT_IDENTIFIED", codes);
        Assert.Contains("NFSE_ACCESS_KEY_IDENTIFIED", codes);
        Assert.Contains("NFSE_PROVIDER_IDENTIFIED", codes);
        Assert.Contains("NFSE_CUSTOMER_IDENTIFIED", codes);
        Assert.Contains("NFSE_SERVICE_IDENTIFIED", codes);
        Assert.Contains("NFSE_TOTALS_IDENTIFIED", codes);
        Assert.Contains("NFSE_XSD_VALID", codes);
        Assert.DoesNotContain("NFSE_XSD_INVALID", codes);
        Assert.Contains("NFSE_STRUCTURAL_INSPECTION_COMPLETED", codes);
        Assert.DoesNotContain("NFSE_LAYOUT_UNSUPPORTED", codes);
        Assert.DoesNotContain(
            result.Findings,
            finding => finding.Message.Contains("12345678000195", StringComparison.Ordinal));
        Assert.Contains(
            result.Findings,
            finding => finding.Message.Contains("**********0195", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Structurally_invalid_nfse_reports_sanitized_xsd_error()
    {
        var invalidXml = ValidNationalNfseXml.Replace(
            "<nDFSe>1001</nDFSe>",
            string.Empty,
            StringComparison.Ordinal);
        var bytes = Encoding.UTF8.GetBytes(invalidXml);
        var handler = new NationalNfseXmlBusinessFileHandler();
        var detection = new BusinessFileDetection("NFS-e nacional", "1.01", 0.99m, "teste");
        await using var content = new MemoryStream(bytes);

        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
            CancellationToken.None);

        var finding = Assert.Single(
            result.Findings,
            item => item.Code == "NFSE_XSD_INVALID");
        Assert.Equal(BusinessFileFindingSeverity.Error, finding.Severity);
        Assert.Contains("NFSe-ESQUEMAS_XSD-v1.01-20260209", finding.Message);
        Assert.DoesNotContain("Prestador Fictício", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Layout_without_active_schema_is_reported_without_guessing()
    {
        var legacyXml = ValidNationalNfseXml.Replace(
            "versao=\"1.01\"",
            "versao=\"1.00\"",
            StringComparison.Ordinal);
        var bytes = Encoding.UTF8.GetBytes(legacyXml);
        var handler = new NationalNfseXmlBusinessFileHandler();
        var detection = new BusinessFileDetection("NFS-e nacional", "1.00", 0.99m, "teste");
        await using var content = new MemoryStream(bytes);

        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
            CancellationToken.None);

        Assert.Contains(result.Findings, item => item.Code == "NFSE_LAYOUT_UNSUPPORTED");
        Assert.DoesNotContain(
            result.Findings,
            item => item.Code is "NFSE_XSD_VALID" or "NFSE_XSD_INVALID");
    }

    [Fact]
    public void Handler_catalog_prefers_national_nfse_over_generic_xml()
    {
        var bytes = Encoding.UTF8.GetBytes(ValidNationalNfseXml);
        var probe = new BusinessFileProbe("servico.xml", "application/xml", bytes.Length, bytes);
        var catalog = new BusinessFileHandlerCatalog(
            [
                new GenericXmlBusinessFileHandler(),
                new NFeXmlBusinessFileHandler(),
                new NationalNfseXmlBusinessFileHandler(),
            ]);

        Assert.IsType<NationalNfseXmlBusinessFileHandler>(catalog.Resolve(probe));
    }

    [Fact]
    public async Task Preview_builder_creates_human_readable_national_nfse_view()
    {
        var builder = new NationalNfseXmlBusinessFilePreviewBuilder();
        var bytes = Encoding.UTF8.GetBytes(ValidNationalNfseXml);
        await using var content = new MemoryStream(bytes);

        var preview = await builder.BuildAsync(
            new BusinessFilePreviewInput("servico.xml", "application/xml", content),
            CancellationToken.None);

        Assert.Equal("NFS-e nacional", preview.DocumentType);
        Assert.Equal("NFS-e nº 1001", preview.Title);
        Assert.Contains("01/10/2026", preview.Subtitle, StringComparison.Ordinal);

        var identification = Assert.Single(
            preview.Sections,
            section => section.Title == "Identificação");
        Assert.Contains(
            identification.Fields,
            field => field.Label == "Local de emissão"
                && field.Value == "Sete Lagoas/MG");
        Assert.DoesNotContain(
            identification.Fields,
            field => field.Value.Contains(
                "NFS3167202212345678000195000000000100120261234567890",
                StringComparison.Ordinal));

        var provider = Assert.Single(
            preview.Sections,
            section => section.Title == "Prestador");
        Assert.Contains(
            provider.Fields,
            field => field.Value == "**********0195");

        var service = Assert.Single(
            preview.Sections,
            section => section.Title == "Serviço prestado");
        Assert.Contains(
            service.Fields,
            field => field.Label == "Código de tributação nacional"
                && field.Value == "010101");

        var totals = Assert.Single(
            preview.Sections,
            section => section.Title == "Totais declarados");
        Assert.Contains(
            totals.Fields,
            field => field.Label == "Valor líquido"
                && field.Value == "R$ 950,00");
        Assert.Contains("não substitui o DANFS-e", preview.Disclaimer, StringComparison.Ordinal);
        Assert.Empty(preview.Tables);

        var snapshot = new BusinessFileSnapshot(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "servico.xml",
            "application/xml",
            bytes.Length,
            new string('b', 64),
            BusinessFileStatus.Completed,
            "NFS-e nacional",
            "1.01",
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow,
            []);
        Assert.True(BusinessFilePresentation.HasSemanticPreview(snapshot));
    }

    [Fact]
    public async Task Preview_and_handler_reject_dtd_and_external_entities()
    {
        const string xml = """
            <!DOCTYPE NFSe [<!ENTITY secret SYSTEM "file:///etc/passwd">]>
            <NFSe xmlns="http://www.sped.fazenda.gov.br/nfse" versao="1.01">
              <infNFSe><x>&secret;</x></infNFSe>
            </NFSe>
            """;
        var bytes = Encoding.UTF8.GetBytes(xml);
        var probe = new BusinessFileProbe("malicioso.xml", "application/xml", bytes.Length, bytes);
        var handler = new NationalNfseXmlBusinessFileHandler();

        Assert.True(handler.CanHandle(probe));
        await Assert.ThrowsAsync<XmlException>(
            () => handler.DetectAsync(probe, CancellationToken.None));

        var builder = new NationalNfseXmlBusinessFilePreviewBuilder();
        await using var content = new MemoryStream(bytes);
        await Assert.ThrowsAsync<XmlException>(
            () => builder.BuildAsync(
                new BusinessFilePreviewInput("malicioso.xml", "application/xml", content),
                CancellationToken.None));
    }
}
