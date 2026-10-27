using System.Text;
using System.Xml;
using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Domain.BusinessFiles;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class GenericXmlBusinessFileHandlerTests
{
    [Fact]
    public async Task Valid_xml_is_detected_and_analyzed_without_network_access()
    {
        var handler = new GenericXmlBusinessFileHandler();
        var bytes = Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\"?><root versao=\"1.2\" xmlns=\"urn:test\"><item /></root>");
        var probe = new BusinessFileProbe(
            "sample.xml",
            "application/xml",
            bytes.Length,
            bytes);

        Assert.True(handler.CanHandle(probe));
        var detection = await handler.DetectAsync(probe, CancellationToken.None);
        Assert.Equal("XML:root", detection.Format);
        Assert.Equal("1.2", detection.LayoutVersion);
        Assert.Equal(0.70m, detection.Confidence);

        await using var content = new MemoryStream(bytes);
        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
            CancellationToken.None);
        var finding = Assert.Single(result.Findings);
        Assert.Equal("XML_STRUCTURE_VALID", finding.Code);
        Assert.Equal(BusinessFileFindingSeverity.Information, finding.Severity);
        Assert.Contains("urn:test", finding.Message, StringComparison.Ordinal);

        Assert.Null(
            await handler.GenerateAsync(
                new BusinessFileGenerationRequest(
                    Guid.NewGuid(),
                    "report",
                    new Dictionary<string, string>()),
                CancellationToken.None));
    }

    [Fact]
    public async Task Dtd_and_external_entities_are_prohibited()
    {
        var handler = new GenericXmlBusinessFileHandler();
        var bytes = Encoding.UTF8.GetBytes(
            "<!DOCTYPE root [<!ENTITY secret SYSTEM \"file:///etc/passwd\">]><root>&secret;</root>");
        var probe = new BusinessFileProbe(
            "malicious.xml",
            "application/xml",
            bytes.Length,
            bytes);

        Assert.True(handler.CanHandle(probe));
        await Assert.ThrowsAsync<XmlException>(
            () => handler.DetectAsync(probe, CancellationToken.None));
    }

    [Fact]
    public void Non_xml_prefix_is_not_claimed()
    {
        var handler = new GenericXmlBusinessFileHandler();
        var probe = new BusinessFileProbe(
            "file.txt",
            "text/plain",
            4,
            "text"u8.ToArray());

        Assert.False(handler.CanHandle(probe));
    }
}

