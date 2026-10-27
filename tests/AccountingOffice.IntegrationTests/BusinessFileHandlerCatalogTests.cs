using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Domain.BusinessFiles;
using AccountingOffice.Domain.Common;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class BusinessFileHandlerCatalogTests
{
    private static readonly BusinessFileProbe Probe =
        new("nota.xml", "application/xml", 128, "<NFe"u8.ToArray());

    [Fact]
    public void Catalog_returns_null_when_no_handler_recognizes_file()
    {
        var catalog = new BusinessFileHandlerCatalog(
            [new FakeHandler("Other", "1.0.0", 1, false)]);

        Assert.Null(catalog.Resolve(Probe));
    }

    [Fact]
    public async Task Catalog_selects_highest_priority_handler_and_contract_executes()
    {
        var selected = new FakeHandler("NFe", "2.0.0", 20, true);
        var catalog = new BusinessFileHandlerCatalog(
            [
                new FakeHandler("GenericXml", "1.0.0", 10, true),
                selected,
            ]);

        var handler = Assert.IsType<FakeHandler>(catalog.Resolve(Probe));
        Assert.Same(selected, handler);
        Assert.Equal("NFe", handler.Name);
        Assert.Equal("2.0.0", handler.Version);

        var detection = await handler.DetectAsync(Probe, CancellationToken.None);
        Assert.Equal("NFe", detection.Format);
        Assert.Equal("4.00", detection.LayoutVersion);
        Assert.Equal(0.99m, detection.Confidence);
        Assert.NotEmpty(detection.Reason);

        await using var input = new MemoryStream("<NFe />"u8.ToArray());
        var result = await handler.AnalyzeAsync(
            new BusinessFileAnalysisInput(Guid.NewGuid(), input, detection),
            CancellationToken.None);
        Assert.Equal(BusinessFileFindingSeverity.Information, Assert.Single(result.Findings).Severity);

        var request = new BusinessFileGenerationRequest(
            Guid.NewGuid(),
            "report",
            new Dictionary<string, string> { ["format"] = "json" });
        var generated = Assert.IsType<BusinessFileGeneratedArtifact>(
            await handler.GenerateAsync(request, CancellationToken.None));
        Assert.Equal("report.json", generated.FileName);
        Assert.Equal("application/json", generated.ContentType);
        await generated.Content.DisposeAsync();
    }

    [Fact]
    public void Catalog_rejects_ambiguous_handlers_with_same_priority()
    {
        var catalog = new BusinessFileHandlerCatalog(
            [
                new FakeHandler("First", "1.0.0", 10, true),
                new FakeHandler("Second", "1.0.0", 10, true),
            ]);

        Assert.Throws<DomainConflictException>(() => catalog.Resolve(Probe));
    }

    private sealed class FakeHandler(
        string name,
        string version,
        int priority,
        bool handles) : IBusinessFileHandler
    {
        public string Name { get; } = name;
        public string Version { get; } = version;
        public int Priority { get; } = priority;

        public bool CanHandle(BusinessFileProbe probe) =>
            handles && probe.SizeBytes > 0 && probe.Prefix.Length > 0;

        public Task<BusinessFileDetection> DetectAsync(
            BusinessFileProbe probe,
            CancellationToken cancellationToken) =>
            Task.FromResult(
                new BusinessFileDetection(
                    Name,
                    "4.00",
                    0.99m,
                    $"Reconhecido a partir de {probe.FileName}."));

        public Task<BusinessFileAnalysisResult> AnalyzeAsync(
            BusinessFileAnalysisInput input,
            CancellationToken cancellationToken) =>
            Task.FromResult(
                new BusinessFileAnalysisResult(
                    [
                        new BusinessFileFindingData(
                            "FILE_RECOGNIZED",
                            BusinessFileFindingSeverity.Information,
                            $"Arquivo {input.BusinessFileId} reconhecido."),
                    ]));

        public Task<BusinessFileGeneratedArtifact?> GenerateAsync(
            BusinessFileGenerationRequest request,
            CancellationToken cancellationToken)
        {
            Stream content = new MemoryStream("{}"u8.ToArray());
            return Task.FromResult<BusinessFileGeneratedArtifact?>(
                new BusinessFileGeneratedArtifact(
                    content,
                    $"{request.ArtifactPurpose}.json",
                    "application/json"));
        }
    }
}

