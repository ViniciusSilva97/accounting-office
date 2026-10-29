using System.Text;
using AccountingOffice.Api;
using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Domain.BusinessFiles;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class Aej002BusinessFileHandlerTests
{
    private const string EmployerTaxId = "12345678000195";
    private const string EmployeeCpf = "01234567890";
    private static readonly byte[] ValidSample = File.ReadAllBytes(
        Path.Combine(AppContext.BaseDirectory, "Samples", "sample-aej-002.txt"));

    [Fact]
    public async Task Aej002_is_detected_and_analyzed_without_exposing_identifiers()
    {
        var handler = new Aej002BusinessFileHandler();
        var probe = new BusinessFileProbe("jornada.txt", "text/plain", ValidSample.Length, ValidSample);

        Assert.True(handler.CanHandle(probe));
        var detection = await handler.DetectAsync(probe, CancellationToken.None);
        Assert.Equal("AEJ", detection.Format);
        Assert.Equal("002", detection.LayoutVersion);
        Assert.Equal(0.99m, detection.Confidence);

        await using var content = new MemoryStream(ValidSample);
        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
            CancellationToken.None);
        var codes = result.Findings.Select(finding => finding.Code).ToArray();

        Assert.Contains("AEJ_FILE_IDENTIFIED", codes);
        Assert.Contains("AEJ_PERIOD_IDENTIFIED", codes);
        Assert.Contains("AEJ_RECORD_COUNTS", codes);
        Assert.Contains("AEJ_TRAILER_VALID", codes);
        Assert.Contains("AEJ_REFERENCES_VALID", codes);
        Assert.Contains("AEJ_SENSITIVE_MARKINGS_SUMMARY", codes);
        Assert.Contains("AEJ_SIGNATURE_DECLARED", codes);
        Assert.Contains("AEJ_STRUCTURE_VALID", codes);
        Assert.Contains("AEJ_INSPECTION_COMPLETED", codes);
        Assert.DoesNotContain(result.Findings, finding => finding.Message.Contains(EmployerTaxId, StringComparison.Ordinal));
        Assert.DoesNotContain(result.Findings, finding => finding.Message.Contains(EmployeeCpf, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Preview_organizes_journey_data_and_marks_manual_entries()
    {
        var builder = new Aej002BusinessFilePreviewBuilder();
        await using var content = new MemoryStream(ValidSample);

        var preview = await builder.BuildAsync(
            new BusinessFilePreviewInput("AEJ-ficticio.txt", "text/plain", content),
            CancellationToken.None);

        Assert.Equal("AEJ", preview.DocumentType);
        Assert.Equal("Arquivo Eletrônico de Jornada", preview.Title);
        Assert.Equal("aej", preview.PrintVariant);
        Assert.Contains("leiaute 002", preview.Subtitle, StringComparison.Ordinal);

        var identification = Assert.Single(preview.Sections, section => section.Title == "Identificação do arquivo");
        Assert.Contains(identification.Fields, field => field.Label == "Leiaute" && field.Value == "002");
        Assert.DoesNotContain(identification.Fields, field => field.Value.Contains(EmployerTaxId, StringComparison.Ordinal));

        var punches = Assert.Single(preview.Tables, table => table.Title == "Marcações de jornada");
        Assert.Equal(4, punches.Rows.Count);
        Assert.All(punches.Rows, row => Assert.DoesNotContain(EmployeeCpf, row));
        Assert.Contains(punches.Rows, row => row[5] == "Incluída manualmente" && row[7] == "Inclusao manual justificada");

        var schedules = Assert.Single(preview.Tables, table => table.Title == "Horários contratuais");
        Assert.Equal("08:00–12:00 · 2: 13:00–17:00", Assert.Single(schedules.Rows)[2].Replace("1: ", string.Empty, StringComparison.Ordinal));
        Assert.Contains("não calcula jornada", preview.Disclaimer, StringComparison.Ordinal);

        var snapshot = new BusinessFileSnapshot(
            Guid.NewGuid(), Guid.NewGuid(), "AEJ.txt", "text/plain", ValidSample.Length,
            new string('a', 64), BusinessFileStatus.Completed, "AEJ", "002",
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, []);
        Assert.True(BusinessFilePresentation.HasSemanticPreview(snapshot));
    }

    [Fact]
    public async Task Invalid_references_and_trailer_are_reported_without_changing_the_file()
    {
        var text = Encoding.Latin1.GetString(ValidSample)
            .Replace("|1|E|001|O|ADM-8H|", "|9|E|001|O|INEXISTENTE|", StringComparison.Ordinal)
            .Replace("99|1|1|1|1|4|0|1|1", "99|1|1|1|1|9|0|1|1", StringComparison.Ordinal);
        var bytes = Encoding.Latin1.GetBytes(text);
        var handler = new Aej002BusinessFileHandler();
        var detection = new BusinessFileDetection("AEJ", "002", 0.99m, "teste");
        await using var content = new MemoryStream(bytes);

        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
            CancellationToken.None);

        Assert.Contains(result.Findings, finding => finding.Code == "AEJ_REFERENCES_INVALID");
        Assert.Contains(result.Findings, finding => finding.Code == "AEJ_TRAILER_INVALID");
    }

    [Fact]
    public async Task Older_layout_is_preserved_as_explicitly_unsupported()
    {
        var text = Encoding.Latin1.GetString(ValidSample)
            .Replace("|002\r\n", "|001\r\n", StringComparison.Ordinal);
        var bytes = Encoding.Latin1.GetBytes(text);
        var handler = new Aej002BusinessFileHandler();
        var probe = new BusinessFileProbe("AEJ-antigo.txt", "text/plain", bytes.Length, bytes);

        Assert.True(handler.CanHandle(probe));
        var detection = await handler.DetectAsync(probe, CancellationToken.None);
        Assert.Equal("AEJ (leiaute não suportado)", detection.Format);
        Assert.Equal("001", detection.LayoutVersion);

        await using var content = new MemoryStream(bytes);
        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
            CancellationToken.None);
        Assert.Contains(result.Findings, finding => finding.Code == "AEJ_LAYOUT_UNSUPPORTED");
    }

    [Fact]
    public void Handler_catalog_selects_aej_before_fallbacks()
    {
        var probe = new BusinessFileProbe(
            "arquivo-sem-extensao",
            "application/octet-stream",
            ValidSample.Length,
            ValidSample);
        var catalog = new BusinessFileHandlerCatalog(
            [new GenericXmlBusinessFileHandler(), new Afd004BusinessFileHandler(), new Aej002BusinessFileHandler()]);

        Assert.IsType<Aej002BusinessFileHandler>(catalog.Resolve(probe));
    }
}
