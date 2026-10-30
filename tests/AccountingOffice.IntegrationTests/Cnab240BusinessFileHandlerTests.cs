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
    public async Task Remittance_is_visualized_with_masked_payer_and_declared_title()
    {
        var builder = new Cnab240BusinessFilePreviewBuilder();
        await using var content = new MemoryStream(RemittanceSample);

        var preview = await builder.BuildAsync(
            new BusinessFilePreviewInput("cobranca.rem", "text/plain", content),
            CancellationToken.None);

        var collection = Assert.Single(
            preview.Tables,
            table => table.Title == "Títulos da remessa de cobrança");
        var title = Assert.Single(collection.Rows);
        Assert.Equal("Entrada de títulos", title[0]);
        Assert.Equal("15/11/2026", title[3]);
        Assert.Equal("R$ 980,00", title[4]);
        Assert.Contains("CLIENTE PAGADOR FICTICIO", title[5], StringComparison.Ordinal);
        Assert.DoesNotContain("098765432000198", title[5], StringComparison.Ordinal);
        Assert.Equal("Completo", title[7]);
    }

    [Fact]
    public async Task Remittance_analysis_reports_complete_pq_pair_and_declared_value()
    {
        var handler = new Cnab240BusinessFileHandler();
        await using var content = new MemoryStream(RemittanceSample);

        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(
                Guid.NewGuid(), content,
                new BusinessFileDetection("CNAB 240", "109", 0.99m, "teste")),
            CancellationToken.None);

        Assert.Contains(result.Findings, finding =>
            finding.Code == "CNAB240_COLLECTION_REMITTANCE_COUNTS"
            && finding.Severity == BusinessFileFindingSeverity.Information
            && finding.Message.Contains("1 título(s)", StringComparison.Ordinal));
        Assert.Contains(result.Findings, finding =>
            finding.Code == "CNAB240_COLLECTION_REMITTANCE_VALUES"
            && finding.Message.Contains("R$ 980,00", StringComparison.Ordinal));
        Assert.Contains(result.Findings, finding => finding.Code == "CNAB240_STRUCTURE_VALID");
        Assert.DoesNotContain(result.Findings, finding =>
            finding.Message.Contains("098765432000198", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Entry_segment_p_without_q_is_reported_as_structural_error()
    {
        var text = Encoding.Latin1.GetString(RemittanceSample);
        var segmentQ = text.IndexOf("0010001300002Q", StringComparison.Ordinal);
        Assert.True(segmentQ >= 0);
        var chars = text.ToCharArray();
        chars[segmentQ + 13] = 'Y';
        var handler = new Cnab240BusinessFileHandler();
        await using var content = new MemoryStream(Encoding.Latin1.GetBytes(chars));

        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(
                Guid.NewGuid(), content,
                new BusinessFileDetection("CNAB 240", "109", 0.99m, "teste")),
            CancellationToken.None);

        Assert.Contains(result.Findings, finding => finding.Code == "CNAB240_STRUCTURE_INVALID");
        Assert.Contains(result.Findings, finding =>
            finding.Code == "CNAB240_COLLECTION_REMITTANCE_COUNTS"
            && finding.Severity == BusinessFileFindingSeverity.Error);
    }

    [Fact]
    public async Task Segment_q_without_previous_p_is_reported_as_structural_error()
    {
        var text = Encoding.Latin1.GetString(RemittanceSample);
        var segmentP = text.IndexOf("0010001300001P", StringComparison.Ordinal);
        Assert.True(segmentP >= 0);
        var chars = text.ToCharArray();
        chars[segmentP + 13] = 'Y';
        var handler = new Cnab240BusinessFileHandler();
        await using var content = new MemoryStream(Encoding.Latin1.GetBytes(chars));

        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(
                Guid.NewGuid(), content,
                new BusinessFileDetection("CNAB 240", "109", 0.99m, "teste")),
            CancellationToken.None);

        Assert.Contains(result.Findings, finding => finding.Code == "CNAB240_STRUCTURE_INVALID");
    }

    [Fact]
    public async Task Instruction_segment_p_without_optional_q_remains_structurally_valid()
    {
        var text = Encoding.Latin1.GetString(RemittanceSample);
        var segmentP = text.IndexOf("0010001300001P", StringComparison.Ordinal);
        var segmentQ = text.IndexOf("0010001300002Q", StringComparison.Ordinal);
        Assert.True(segmentP >= 0);
        Assert.True(segmentQ >= 0);
        var chars = text.ToCharArray();
        chars[segmentP + 15] = '0';
        chars[segmentP + 16] = '2';
        chars[segmentQ + 13] = 'Y';
        var handler = new Cnab240BusinessFileHandler();
        await using var content = new MemoryStream(Encoding.Latin1.GetBytes(chars));

        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(
                Guid.NewGuid(), content,
                new BusinessFileDetection("CNAB 240", "109", 0.99m, "teste")),
            CancellationToken.None);

        Assert.Contains(result.Findings, finding => finding.Code == "CNAB240_STRUCTURE_VALID");
        Assert.Contains(result.Findings, finding =>
            finding.Code == "CNAB240_COLLECTION_REMITTANCE_COUNTS"
            && finding.Severity == BusinessFileFindingSeverity.Information);
    }

    [Fact]
    public async Task Mismatched_pq_movement_is_reported_as_structural_error()
    {
        var text = Encoding.Latin1.GetString(RemittanceSample);
        var segmentQ = text.IndexOf("0010001300002Q", StringComparison.Ordinal);
        Assert.True(segmentQ >= 0);
        var chars = text.ToCharArray();
        chars[segmentQ + 15] = '0';
        chars[segmentQ + 16] = '2';
        var handler = new Cnab240BusinessFileHandler();
        await using var content = new MemoryStream(Encoding.Latin1.GetBytes(chars));

        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(
                Guid.NewGuid(), content,
                new BusinessFileDetection("CNAB 240", "109", 0.99m, "teste")),
            CancellationToken.None);

        Assert.Contains(result.Findings, finding => finding.Code == "CNAB240_STRUCTURE_INVALID");
    }

    [Fact]
    public async Task Invalid_p_amount_is_reported_without_exposing_raw_value()
    {
        var text = Encoding.Latin1.GetString(RemittanceSample);
        var segmentP = text.IndexOf("0010001300001P", StringComparison.Ordinal);
        Assert.True(segmentP >= 0);
        var chars = text.ToCharArray();
        "VALOR-INVALIDO!!".CopyTo(0, chars, segmentP + 85, 15);
        var handler = new Cnab240BusinessFileHandler();
        await using var content = new MemoryStream(Encoding.Latin1.GetBytes(chars));

        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(
                Guid.NewGuid(), content,
                new BusinessFileDetection("CNAB 240", "109", 0.99m, "teste")),
            CancellationToken.None);

        Assert.Contains(result.Findings, finding => finding.Code == "CNAB240_STRUCTURE_INVALID");
        Assert.DoesNotContain(result.Findings, finding =>
            finding.Message.Contains("VALOR-INVALIDO", StringComparison.Ordinal));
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
        Assert.Contains(details.Rows, row => row[3] == "T" && row[4] == "06");
        var collection = Assert.Single(preview.Tables, table => table.Title == "Títulos do retorno de cobrança");
        var title = Assert.Single(collection.Rows);
        Assert.Equal("Liquidação", title[0]);
        Assert.Equal("R$ 1.250,00", title[4]);
        Assert.Equal("R$ 1.255,00", title[5]);
        Assert.Equal("R$ 1.252,50", title[6]);
        Assert.Contains("PAGADOR FICTICIO LTDA", title[9], StringComparison.Ordinal);
        Assert.DoesNotContain("098765432000198", title[9], StringComparison.Ordinal);
        Assert.Contains("não confirma aceite", preview.Disclaimer, StringComparison.Ordinal);

        var snapshot = new BusinessFileSnapshot(
            Guid.NewGuid(), Guid.NewGuid(), "cobranca.ret", "text/plain", ReturnSample.Length,
            new string('a', 64), BusinessFileStatus.Completed, "CNAB 240", "109",
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, []);
        Assert.True(BusinessFilePresentation.HasSemanticPreview(snapshot));
    }

    [Fact]
    public async Task Return_analysis_reports_complete_tu_pair_and_declared_values()
    {
        var handler = new Cnab240BusinessFileHandler();
        await using var content = new MemoryStream(ReturnSample);

        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(
                Guid.NewGuid(),
                content,
                new BusinessFileDetection("CNAB 240", "109", 0.99m, "teste")),
            CancellationToken.None);

        Assert.Contains(result.Findings, finding =>
            finding.Code == "CNAB240_COLLECTION_RETURN_COUNTS"
            && finding.Severity == BusinessFileFindingSeverity.Information
            && finding.Message.Contains("1 par(es) T/U completo(s)", StringComparison.Ordinal));
        Assert.Contains(result.Findings, finding =>
            finding.Code == "CNAB240_COLLECTION_RETURN_VALUES"
            && finding.Message.Contains("R$ 1.255,00", StringComparison.Ordinal));
        Assert.Contains(result.Findings, finding => finding.Code == "CNAB240_STRUCTURE_VALID");
        Assert.DoesNotContain(result.Findings, finding =>
            finding.Message.Contains("098765432000198", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Segment_t_without_corresponding_u_is_reported_as_structural_error()
    {
        var text = Encoding.Latin1.GetString(ReturnSample);
        var segmentU = text.IndexOf("0010001300002U", StringComparison.Ordinal);
        Assert.True(segmentU >= 0);
        var chars = text.ToCharArray();
        chars[segmentU + 13] = 'Y';
        var handler = new Cnab240BusinessFileHandler();
        await using var content = new MemoryStream(Encoding.Latin1.GetBytes(chars));

        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(
                Guid.NewGuid(),
                content,
                new BusinessFileDetection("CNAB 240", "109", 0.99m, "teste")),
            CancellationToken.None);

        Assert.Contains(result.Findings, finding => finding.Code == "CNAB240_STRUCTURE_INVALID");
        Assert.Contains(result.Findings, finding =>
            finding.Code == "CNAB240_COLLECTION_RETURN_COUNTS"
            && finding.Severity == BusinessFileFindingSeverity.Error);
    }

    [Fact]
    public async Task Invalid_tu_amount_is_reported_without_exposing_raw_value()
    {
        var text = Encoding.Latin1.GetString(ReturnSample);
        var segmentU = text.IndexOf("0010001300002U", StringComparison.Ordinal);
        Assert.True(segmentU >= 0);
        var chars = text.ToCharArray();
        "VALOR-INVALIDO!!".CopyTo(0, chars, segmentU + 77, 15);
        var handler = new Cnab240BusinessFileHandler();
        await using var content = new MemoryStream(Encoding.Latin1.GetBytes(chars));

        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(
                Guid.NewGuid(),
                content,
                new BusinessFileDetection("CNAB 240", "109", 0.99m, "teste")),
            CancellationToken.None);

        Assert.Contains(result.Findings, finding => finding.Code == "CNAB240_STRUCTURE_INVALID");
        Assert.DoesNotContain(result.Findings, finding =>
            finding.Message.Contains("VALOR-INVALIDO", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Segment_u_without_previous_t_is_reported_as_structural_error()
    {
        var text = Encoding.Latin1.GetString(ReturnSample);
        var segmentT = text.IndexOf("0010001300001T", StringComparison.Ordinal);
        Assert.True(segmentT >= 0);
        var chars = text.ToCharArray();
        chars[segmentT + 13] = 'Y';
        var handler = new Cnab240BusinessFileHandler();
        await using var content = new MemoryStream(Encoding.Latin1.GetBytes(chars));

        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(
                Guid.NewGuid(),
                content,
                new BusinessFileDetection("CNAB 240", "109", 0.99m, "teste")),
            CancellationToken.None);

        Assert.Contains(result.Findings, finding => finding.Code == "CNAB240_STRUCTURE_INVALID");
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
