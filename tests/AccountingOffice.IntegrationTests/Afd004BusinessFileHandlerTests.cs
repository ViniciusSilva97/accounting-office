using System.Globalization;
using System.Text;
using AccountingOffice.Api;
using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Domain.BusinessFiles;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class Afd004BusinessFileHandlerTests
{
    private const string EmployerTaxId = "12345678000195";
    private const string EmployeeCpf = "012345678901";
    private static readonly byte[] ValidSample = File.ReadAllBytes(
        Path.Combine(AppContext.BaseDirectory, "Samples", "sample-afd-004.txt"));

    [Fact]
    public async Task Afd004_is_detected_and_analyzed_without_exposing_identifiers()
    {
        var bytes = ValidSample;
        var handler = new Afd004BusinessFileHandler();
        var probe = new BusinessFileProbe("dados.txt", "text/plain", bytes.Length, bytes);

        Assert.True(handler.CanHandle(probe));
        var detection = await handler.DetectAsync(probe, CancellationToken.None);
        Assert.Equal("AFD", detection.Format);
        Assert.Equal("004", detection.LayoutVersion);
        Assert.Equal(0.99m, detection.Confidence);

        await using var content = new MemoryStream(bytes);
        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
            CancellationToken.None);
        var codes = result.Findings.Select(finding => finding.Code).ToArray();

        Assert.Contains("AFD_FILE_IDENTIFIED", codes);
        Assert.Contains("AFD_PERIOD_IDENTIFIED", codes);
        Assert.Contains("AFD_RECORD_COUNTS", codes);
        Assert.Contains("AFD_NSR_ORDER_VALID", codes);
        Assert.Contains("AFD_CRC_VALID", codes);
        Assert.Contains("AFD_TRAILER_VALID", codes);
        Assert.Contains("AFD_SIGNATURE_DECLARED", codes);
        Assert.Contains("AFD_STRUCTURE_VALID", codes);
        Assert.Contains("AFD_INSPECTION_COMPLETED", codes);
        Assert.DoesNotContain(result.Findings, finding => finding.Message.Contains(EmployerTaxId, StringComparison.Ordinal));
        Assert.DoesNotContain(result.Findings, finding => finding.Message.Contains(EmployeeCpf, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Preview_organizes_punches_employees_and_events_with_masking()
    {
        var bytes = ValidSample;
        var builder = new Afd004BusinessFilePreviewBuilder();
        await using var content = new MemoryStream(bytes);

        var preview = await builder.BuildAsync(
            new BusinessFilePreviewInput("AFD-ficticio.txt", "text/plain", content),
            CancellationToken.None);

        Assert.Equal("AFD", preview.DocumentType);
        Assert.Equal("Arquivo Fonte de Dados", preview.Title);
        Assert.Equal("afd", preview.PrintVariant);
        Assert.Contains("leiaute 004", preview.Subtitle, StringComparison.Ordinal);

        var identification = Assert.Single(preview.Sections, section => section.Title == "Identificação do arquivo");
        Assert.Contains(identification.Fields, field => field.Label == "Leiaute" && field.Value == "004");
        Assert.DoesNotContain(identification.Fields, field => field.Value.Contains(EmployerTaxId, StringComparison.Ordinal));

        var punches = Assert.Single(preview.Tables, table => table.Title == "Marcações de ponto");
        Assert.Equal(2, punches.Rows.Count);
        Assert.All(punches.Rows, row => Assert.DoesNotContain(EmployeeCpf, row));
        Assert.Contains(punches.Rows, row => row[3] == "REP-P" && row[5] == "Off-line");

        var employees = Assert.Single(preview.Tables, table => table.Title == "Movimentações de empregados");
        Assert.Equal("Inclusão de empregado", Assert.Single(employees.Rows)[2]);
        Assert.Contains("não substitui o arquivo oficial", preview.Disclaimer, StringComparison.Ordinal);

        var snapshot = new BusinessFileSnapshot(
            Guid.NewGuid(), Guid.NewGuid(), "AFD.txt", "text/plain", bytes.Length,
            new string('a', 64), BusinessFileStatus.Completed, "AFD", "004",
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, []);
        Assert.True(BusinessFilePresentation.HasSemanticPreview(snapshot));
    }

    [Fact]
    public async Task Invalid_crc_and_trailer_are_reported_without_changing_the_file()
    {
        var validTrailer = "999999999" + Fixed(0, 9) + Fixed(1, 9) + Fixed(0, 9)
            + Fixed(1, 9) + Fixed(1, 9) + Fixed(1, 9) + "9";
        var invalidTrailer = "999999999" + Fixed(0, 9) + Fixed(9, 9) + Fixed(0, 9)
            + Fixed(1, 9) + Fixed(1, 9) + Fixed(1, 9) + "9";
        var text = BuildValidAfd()
            .Replace("2026-10-02T08:00:00-0300", "2026-10-02T08:01:00-0300", StringComparison.Ordinal)
            .Replace(validTrailer, invalidTrailer, StringComparison.Ordinal);
        var bytes = Encoding.Latin1.GetBytes(text);
        var handler = new Afd004BusinessFileHandler();
        var detection = new BusinessFileDetection("AFD", "004", 0.99m, "teste");
        await using var content = new MemoryStream(bytes);

        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
            CancellationToken.None);

        Assert.Contains(result.Findings, finding => finding.Code == "AFD_CRC_INVALID");
        Assert.Contains(result.Findings, finding => finding.Code == "AFD_TRAILER_INVALID");
    }

    [Fact]
    public async Task Older_layout_is_preserved_as_explicitly_unsupported()
    {
        var header = BuildHeader("003");
        var bytes = Encoding.Latin1.GetBytes($"{header}\r\n");
        var handler = new Afd004BusinessFileHandler();
        var probe = new BusinessFileProbe("AFD-antigo.txt", "text/plain", bytes.Length, bytes);

        Assert.True(handler.CanHandle(probe));
        var detection = await handler.DetectAsync(probe, CancellationToken.None);
        Assert.Equal("AFD (leiaute não suportado)", detection.Format);

        await using var content = new MemoryStream(bytes);
        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), content, detection),
            CancellationToken.None);
        Assert.Contains(result.Findings, finding => finding.Code == "AFD_LAYOUT_UNSUPPORTED");
    }

    [Fact]
    public void Handler_catalog_selects_afd_before_fallbacks()
    {
        var bytes = Encoding.Latin1.GetBytes(BuildValidAfd());
        var probe = new BusinessFileProbe("arquivo-sem-extensao", "application/octet-stream", bytes.Length, bytes);
        var catalog = new BusinessFileHandlerCatalog(
            [new GenericXmlBusinessFileHandler(), new Afd004BusinessFileHandler()]);

        Assert.IsType<Afd004BusinessFileHandler>(catalog.Resolve(probe));
    }

    internal static string BuildValidAfd()
    {
        var lines = new[]
        {
            BuildHeader("004"),
            WithCrc(Fixed(1, 9) + "3" + "2026-10-02T08:00:00-0300" + Fit(EmployeeCpf, 12)),
            WithCrc(Fixed(2, 9) + "5" + "2026-10-02T08:05:00-0300" + "I" + Fit(EmployeeCpf, 12)
                + Fit("Trabalhador Fictício", 52) + Fit("0001", 4) + Fit("98765432100", 11)),
            Fixed(3, 9) + "6" + "2026-10-02T08:10:00-0300" + "08",
            Fixed(4, 9) + "7" + "2026-10-02T18:00:00-0300" + Fit(EmployeeCpf, 12)
                + "2026-10-02T18:00:01-0300" + "01" + "1" + new string('a', 64),
            "999999999" + Fixed(0, 9) + Fixed(1, 9) + Fixed(0, 9) + Fixed(1, 9) + Fixed(1, 9) + Fixed(1, 9) + "9",
            Fit("ASSINATURA_DIGITAL_EM_ARQUIVO_P7S", 100),
        };
        return string.Join("\r\n", lines) + "\r\n";
    }

    private static string BuildHeader(string layout) => WithCrc(
        "0000000001"
        + "1"
        + Fit(EmployerTaxId, 14)
        + Fit(string.Empty, 14)
        + Fit("Empresa Fictícia de Testes Ltda.", 150)
        + Fit("51202600000000001", 17)
        + "2026-10-01"
        + "2026-10-31"
        + "2026-10-28T09:00:00-0300"
        + layout
        + "1"
        + Fit("98765432000100", 14)
        + Fit("REP-P FICTÍCIO", 30));

    private static string Fit(string value, int length) =>
        value.Length >= length ? value[..length] : value.PadRight(length, ' ');

    private static string Fixed(long value, int length) =>
        value.ToString(CultureInfo.InvariantCulture).PadLeft(length, '0');

    private static string WithCrc(string value)
    {
        ushort crc = 0;
        foreach (var current in Encoding.Latin1.GetBytes(value))
        {
            crc ^= current;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0
                    ? (ushort)((crc >> 1) ^ 0x8408)
                    : (ushort)(crc >> 1);
            }
        }

        return value + crc.ToString("X4", CultureInfo.InvariantCulture);
    }
}
