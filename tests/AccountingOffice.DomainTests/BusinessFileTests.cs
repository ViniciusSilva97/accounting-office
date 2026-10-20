using AccountingOffice.Domain.BusinessFiles;
using AccountingOffice.Domain.Common;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class BusinessFileTests
{
    private static readonly Guid OfficeId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ClientId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ActorId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly DateTimeOffset Now = new(2026, 10, 20, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Received_file_preserves_identity_and_normalizes_hash()
    {
        var file = Create();

        Assert.Equal(BusinessFileStatus.Received, file.Status);
        Assert.Equal(new string('a', 64), file.Sha256);
        Assert.Empty(file.Analyses);
        Assert.Empty(file.Artifacts);
    }

    [Fact]
    public void Analysis_records_handler_layout_and_structured_findings()
    {
        var file = Create();
        file.Queue(Now.AddMinutes(1));
        var analysis = file.BeginAnalysis("NFeXmlHandler", "1.0.0", Now.AddMinutes(2));

        file.CompleteAnalysis(
            analysis.Id,
            "NFe",
            "4.00",
            [
                new BusinessFileFindingData(
                    "NFE_TOTAL_DIVERGENT",
                    BusinessFileFindingSeverity.Divergence,
                    "O total informado diverge da soma dos itens.",
                    "/nfeProc/NFe/infNFe/total",
                    "Revise os valores antes de importar."),
            ],
            Now.AddMinutes(3));

        Assert.Equal(BusinessFileStatus.Completed, file.Status);
        Assert.Equal("NFe", file.DetectedFormat);
        Assert.Equal("4.00", file.DetectedLayoutVersion);
        Assert.Equal(BusinessFileAnalysisStatus.Succeeded, analysis.Status);
        var finding = Assert.Single(analysis.Findings);
        Assert.Equal("NFE_TOTAL_DIVERGENT", finding.Code);
        Assert.Equal(BusinessFileFindingSeverity.Divergence, finding.Severity);
    }

    [Fact]
    public void Unsupported_and_failed_results_are_explicit()
    {
        var unsupported = Create();
        var unsupportedAnalysis = unsupported.BeginAnalysis(
            "FallbackHandler",
            "1.0.0",
            Now.AddMinutes(1));
        unsupported.MarkUnsupported(unsupportedAnalysis.Id, Now.AddMinutes(2));

        Assert.Equal(BusinessFileStatus.Unsupported, unsupported.Status);
        Assert.Equal(BusinessFileAnalysisStatus.Unsupported, unsupportedAnalysis.Status);

        var failed = Create();
        var failedAnalysis = failed.BeginAnalysis(
            "NFeXmlHandler",
            "1.0.0",
            Now.AddMinutes(1));
        failed.FailAnalysis(
            failedAnalysis.Id,
            "O conteúdo não pôde ser analisado.",
            Now.AddMinutes(2));

        Assert.Equal(BusinessFileStatus.Failed, failed.Status);
        Assert.Equal(BusinessFileAnalysisStatus.Failed, failedAnalysis.Status);
        Assert.Equal("O conteúdo não pôde ser analisado.", failedAnalysis.FailureSummary);
    }

    [Fact]
    public void Derived_artifact_requires_a_finished_analysis()
    {
        var file = Create();
        var analysis = file.BeginAnalysis("NFeXmlHandler", "1.0.0", Now.AddMinutes(1));

        Assert.Throws<DomainConflictException>(
            () => file.AddArtifact(
                analysis.Id,
                BusinessFileArtifactType.AnalysisReport,
                Artifact(),
                Now.AddMinutes(2)));

        file.CompleteAnalysis(
            analysis.Id,
            "NFe",
            "4.00",
            [],
            Now.AddMinutes(2));
        var artifact = file.AddArtifact(
            analysis.Id,
            BusinessFileArtifactType.AnalysisReport,
            Artifact(),
            Now.AddMinutes(3));

        Assert.Equal(BusinessFileArtifactType.AnalysisReport, artifact.Type);
        Assert.Equal(analysis.Id, artifact.AnalysisId);
        Assert.Single(file.Artifacts);
    }

    [Fact]
    public void Invalid_hash_and_invalid_state_transition_are_rejected()
    {
        Assert.Throws<DomainValidationException>(
            () => BusinessFile.Create(
                OfficeId,
                ClientId,
                BusinessFileActorKind.OfficeMember,
                ActorId,
                Original() with { Sha256 = "not-a-hash" },
                Now));

        var file = Create();
        file.Queue(Now.AddMinutes(1));
        Assert.Throws<DomainConflictException>(() => file.Queue(Now.AddMinutes(2)));
    }

    private static BusinessFile Create() => BusinessFile.Create(
        OfficeId,
        ClientId,
        BusinessFileActorKind.OfficeMember,
        ActorId,
        Original(),
        Now);

    private static StoredBusinessFileData Original() =>
        new(
            "business-files/original.xml",
            "nota.xml",
            "application/xml",
            512,
            new string('A', 64));

    private static StoredBusinessFileArtifactData Artifact() =>
        new(
            "business-files/report.json",
            "relatorio.json",
            "application/json",
            128,
            new string('b', 64));
}
