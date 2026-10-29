using System.Text;
using AccountingOffice.Api;
using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Domain.BusinessFiles;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class Cnab240BusinessFileHandlerTests
{
    private const string Registration = "12345678000195";
    private const string Account = "000001234567";
    private static readonly byte[] RemittanceSample = File.ReadAllBytes(
        Path.Combine(AppContext.BaseDirectory, "Samples", "sample-cnab240-remessa.rem"));
    private static readonly byte[] ReturnSample = File.ReadAllBytes(
        Path.Combine(AppContext.BaseDirectory, "Samples", "sample-cnab240-retorno.ret"));

    [Fact]
    public async Task Remittance_is_detected_and_analyzed_without_exposing_identifiers()
    {
        var handler = new Cnab240BusinessFileHandler();
        var probe = new BusinessFileProbe(
            "pagamentos.rem",
            "text/plain",
            RemittanceSample.Length,
            RemittanceSample);

        Assert.True(handler.CanHandle(probe));
        var detection = await handler.DetectAsync(probe, CancellationToken.None);
        Assert.Equal("CNAB 240", detection.Format);
        Assert.Equal("109", detection.LayoutVersion);
        Assert.Equal(0.99m, detection.Confidence);

        await using var content = new MemoryStream(RemittanceSample);
        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
            CancellationToken.None);
        var codes = result.Findings.Select(finding => finding.Code).ToArray();

        Assert.Contains("CNAB240_FILE_IDENTIFIED", codes);
        Assert.Contains("CNAB240_COMPANY_IDENTIFIED", codes);
        Assert.Contains("CNAB240_GENERATION_IDENTIFIED", codes);
        Assert.Contains("CNAB240_RECORD_COUNTS", codes);
        Assert.Contains("CNAB240_STRUCTURE_VALID", codes);
        Assert.Contains("CNAB240_INSPECTION_COMPLETED", codes);
        Assert.DoesNotContain("CNAB240_LINE_ENDING_WARNING", codes);
        Assert.DoesNotContain(result.Findings, finding =>
            finding.Message.Contains(Registration, StringComparison.Ordinal)
            || finding.Message.Contains(Account, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Return_is_visualized_with_masking_and_only_common_structural_fields()
    {
        var builder = new Cnab240BusinessFilePreviewBuilder();
        await using var content = new MemoryStream(ReturnSample);

        var preview = await builder.BuildAsync(
            new BusinessFilePreviewInput("cobranca.ret", "text/plain", content),
            CancellationToken.None);

        Assert.Equal("CNAB 240", preview.DocumentType);
        Assert.Equal("Arquivo bancário CNAB 240", preview.Title);
        Assert.Equal("cnab240", preview.PrintVariant);
        Assert.Contains("Retorno", preview.Subtitle, StringComparison.Ordinal);
        var company = Assert.Single(preview.Sections, section => section.Title == "Empresa e conta declaradas");
        Assert.DoesNotContain(company.Fields, field =>
            field.Value.Contains(Registration, StringComparison.Ordinal)
            || field.Value.Contains(Account, StringComparison.Ordinal));
        var details = Assert.Single(preview.Tables, table => table.Title == "Registros de detalhe");
        Assert.Equal(2, details.Rows.Count);
        Assert.Contains(details.Rows, row => row[3] == "T" && row[4] == "02");
        Assert.Contains("não confirma aceite", preview.Disclaimer, StringComparison.Ordinal);

        var snapshot = new BusinessFileSnapshot(
            Guid.NewGuid(), Guid.NewGuid(), "cobranca.ret", "text/plain", ReturnSample.Length,
            new string('a', 64), BusinessFileStatus.Completed, "CNAB 240", "109",
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, []);
        Assert.True(BusinessFilePresentation.HasSemanticPreview(snapshot));
    }

    [Fact]
    public async Task Incorrect_file_trailer_count_is_reported_as_error()
    {
        var text = Encoding.Latin1.GetString(RemittanceSample);
        var lastRecordStart = text.LastIndexOf("00199999", StringComparison.Ordinal);
        Assert.True(lastRecordStart >= 0);
        var chars = text.ToCharArray();
        "000007".CopyTo(0, chars, lastRecordStart + 23, 6);
        var bytes = Encoding.Latin1.GetBytes(chars);
        var handler = new Cnab240BusinessFileHandler();
        await using var content = new MemoryStream(bytes);

        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(
                Guid.NewGuid(),
                content,
                new BusinessFileDetection("CNAB 240", "109", 0.99m, "teste")),
            CancellationToken.None);

        var finding = Assert.Single(result.Findings, item => item.Code == "CNAB240_STRUCTURE_INVALID");
        Assert.Equal(BusinessFileFindingSeverity.Error, finding.Severity);
    }

    [Fact]
    public async Task Record_with_wrong_length_is_rejected_before_analysis()
    {
        var text = Encoding.Latin1.GetString(RemittanceSample);
        var bytes = Encoding.Latin1.GetBytes(text.Remove(300, 1));
        var handler = new Cnab240BusinessFileHandler();
        await using var content = new MemoryStream(bytes);

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() =>
            handler.AnalyzeAsync(
                new BusinessFileAnalysisInput(
                    Guid.NewGuid(),
                    content,
                    new BusinessFileDetection("CNAB 240", "109", 0.99m, "teste")),
                CancellationToken.None));

        Assert.Contains("exatamente 240 posições", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Non_crlf_file_is_accepted_with_explicit_warning()
    {
        var text = Encoding.Latin1.GetString(RemittanceSample)
            .Replace("\r\n", "\n", StringComparison.Ordinal);
        var bytes = Encoding.Latin1.GetBytes(text);
        var handler = new Cnab240BusinessFileHandler();
        await using var content = new MemoryStream(bytes);

        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(
                Guid.NewGuid(),
                content,
                new BusinessFileDetection("CNAB 240", "109", 0.99m, "teste")),
            CancellationToken.None);

        Assert.Contains(result.Findings, finding =>
            finding.Code == "CNAB240_LINE_ENDING_WARNING"
            && finding.Severity == BusinessFileFindingSeverity.Warning);
    }

    [Fact]
    public void Handler_catalog_selects_cnab_by_content_without_extension()
    {
        var probe = new BusinessFileProbe(
            "arquivo-sem-extensao",
            "application/octet-stream",
            RemittanceSample.Length,
            RemittanceSample);
        var catalog = new BusinessFileHandlerCatalog(
            [new OfxBusinessFileHandler(), new Cnab240BusinessFileHandler()]);

        Assert.IsType<Cnab240BusinessFileHandler>(catalog.Resolve(probe));
    }
}
