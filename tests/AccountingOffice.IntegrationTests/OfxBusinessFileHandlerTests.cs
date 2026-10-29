using System.Text;
using AccountingOffice.Api;
using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Domain.BusinessFiles;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class OfxBusinessFileHandlerTests
{
    private const string BankAccount = "12345678";
    private const string CardAccount = "9999888877776666";
    private static readonly byte[] BankSample = File.ReadAllBytes(
        Path.Combine(AppContext.BaseDirectory, "Samples", "sample-bank-1.0.2.ofx"));
    private static readonly byte[] CardSample = File.ReadAllBytes(
        Path.Combine(AppContext.BaseDirectory, "Samples", "sample-card-2.0.3.ofx"));

    [Fact]
    public async Task Sgml_bank_statement_is_detected_and_analyzed_without_exposing_account()
    {
        var handler = new OfxBusinessFileHandler();
        var probe = new BusinessFileProbe("extrato.ofx", "application/x-ofx", BankSample.Length, BankSample);

        Assert.True(handler.CanHandle(probe));
        var detection = await handler.DetectAsync(probe, CancellationToken.None);
        Assert.Equal("OFX", detection.Format);
        Assert.Equal("102 (SGML)", detection.LayoutVersion);
        Assert.Equal(0.99m, detection.Confidence);

        await using var content = new MemoryStream(BankSample);
        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
            CancellationToken.None);
        var codes = result.Findings.Select(finding => finding.Code).ToArray();

        Assert.Contains("OFX_FILE_IDENTIFIED", codes);
        Assert.Contains("OFX_ACCOUNT_IDENTIFIED", codes);
        Assert.Contains("OFX_PERIOD_IDENTIFIED", codes);
        Assert.Contains("OFX_TRANSACTION_COUNTS", codes);
        Assert.Contains("OFX_BALANCE_DECLARED", codes);
        Assert.Contains("OFX_FITID_VALID", codes);
        Assert.Contains("OFX_STRUCTURE_VALID", codes);
        Assert.Contains("OFX_INSPECTION_COMPLETED", codes);
        Assert.DoesNotContain(result.Findings, finding => finding.Message.Contains(BankAccount, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Xml_card_statement_is_detected_and_visualized_with_masking()
    {
        var handler = new OfxBusinessFileHandler();
        var probe = new BusinessFileProbe("cartao.ofx", "application/x-ofx", CardSample.Length, CardSample);
        var detection = await handler.DetectAsync(probe, CancellationToken.None);

        Assert.Equal("203 (XML)", detection.LayoutVersion);
        await using var analysisContent = new MemoryStream(CardSample);
        var analysis = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), analysisContent, detection),
            CancellationToken.None);
        Assert.Contains(analysis.Findings, finding =>
            finding.Code == "OFX_FILE_IDENTIFIED"
            && finding.Message.Contains("cartão de crédito", StringComparison.Ordinal));

        var builder = new OfxBusinessFilePreviewBuilder();
        await using var previewContent = new MemoryStream(CardSample);
        var preview = await builder.BuildAsync(
            new BusinessFilePreviewInput("cartao.ofx", "application/x-ofx", previewContent),
            CancellationToken.None);

        Assert.Equal("OFX", preview.DocumentType);
        Assert.Equal("Extrato financeiro OFX", preview.Title);
        Assert.Equal("ofx", preview.PrintVariant);
        Assert.Contains("Cartão de crédito", preview.Subtitle, StringComparison.Ordinal);
        var account = Assert.Single(preview.Sections, section => section.Title == "Conta declarada");
        Assert.DoesNotContain(account.Fields, field => field.Value.Contains(CardAccount, StringComparison.Ordinal));
        var transactions = Assert.Single(preview.Tables, table => table.Title == "Lançamentos do extrato");
        Assert.Equal(2, transactions.Rows.Count);
        Assert.Contains(transactions.Rows, row => row[1] == "Débito" && row[3].Contains("-89,90", StringComparison.Ordinal));
        Assert.Contains("não realiza conciliação contábil", preview.Disclaimer, StringComparison.Ordinal);

        var snapshot = new BusinessFileSnapshot(
            Guid.NewGuid(), Guid.NewGuid(), "extrato.ofx", "application/x-ofx", CardSample.Length,
            new string('a', 64), BusinessFileStatus.Completed, "OFX", "203 (XML)",
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, []);
        Assert.True(BusinessFilePresentation.HasSemanticPreview(snapshot));
    }

    [Fact]
    public async Task Duplicated_fitid_is_reported_as_error()
    {
        var text = Encoding.ASCII.GetString(BankSample)
            .Replace("FICTICIO-002", "FICTICIO-001", StringComparison.Ordinal);
        var bytes = Encoding.ASCII.GetBytes(text);
        var handler = new OfxBusinessFileHandler();
        var detection = new BusinessFileDetection("OFX", "102 (SGML)", 0.99m, "teste");
        await using var content = new MemoryStream(bytes);

        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
            CancellationToken.None);

        var finding = Assert.Single(result.Findings, item => item.Code == "OFX_FITID_DUPLICATED");
        Assert.Equal(BusinessFileFindingSeverity.Error, finding.Severity);
    }

    [Fact]
    public async Task Missing_required_transaction_data_is_reported_without_raw_content()
    {
        var text = Encoding.ASCII.GetString(BankSample)
            .Replace("<FITID>FICTICIO-002\n", string.Empty, StringComparison.Ordinal)
            .Replace("<TRNAMT>-250.50", "<TRNAMT>valor-invalido", StringComparison.Ordinal);
        var bytes = Encoding.ASCII.GetBytes(text);
        var handler = new OfxBusinessFileHandler();
        var detection = new BusinessFileDetection("OFX", "102 (SGML)", 0.99m, "teste");
        await using var content = new MemoryStream(bytes);

        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
            CancellationToken.None);

        Assert.Contains(result.Findings, finding => finding.Code == "OFX_STRUCTURE_INVALID");
        Assert.DoesNotContain(result.Findings, finding => finding.Message.Contains("valor-invalido", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("<!DOCTYPE OFX [<!ENTITY xxe SYSTEM 'file:///etc/passwd'>]>")]
    [InlineData("<!ENTITY dados 'segredo'>")]
    public async Task Dtd_and_entities_are_rejected(string maliciousDeclaration)
    {
        var text = Encoding.UTF8.GetString(CardSample)
            .Replace("<OFX>", $"{maliciousDeclaration}<OFX>", StringComparison.Ordinal);
        var bytes = Encoding.UTF8.GetBytes(text);

        await using var content = new MemoryStream(bytes);
        var handler = new OfxBusinessFileHandler();
        var detection = new BusinessFileDetection("OFX", "203 (XML)", 0.99m, "teste");
        var exception = await Assert.ThrowsAsync<InvalidDataException>(() =>
            handler.AnalyzeAsync(
                new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
                CancellationToken.None));

        Assert.Contains("DTD e entidades", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Malformed_xml_is_rejected_before_preview()
    {
        var text = Encoding.UTF8.GetString(CardSample)
            .Replace("</CCSTMTRS>", string.Empty, StringComparison.Ordinal);
        await using var content = new MemoryStream(Encoding.UTF8.GetBytes(text));
        var handler = new OfxBusinessFileHandler();
        var detection = new BusinessFileDetection("OFX", "203 (XML)", 0.99m, "teste");

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() =>
            handler.AnalyzeAsync(
                new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
                CancellationToken.None));

        Assert.Contains("não está bem-formado", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Handler_catalog_selects_ofx_by_content_without_extension()
    {
        var probe = new BusinessFileProbe(
            "arquivo-sem-extensao",
            "application/octet-stream",
            BankSample.Length,
            BankSample);
        var catalog = new BusinessFileHandlerCatalog(
            [new GenericXmlBusinessFileHandler(), new OfxBusinessFileHandler()]);

        Assert.IsType<OfxBusinessFileHandler>(catalog.Resolve(probe));
    }
}
