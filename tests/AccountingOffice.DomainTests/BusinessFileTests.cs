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
    public void Received_file_preserves_identity_and_normalizes_metadata()
    {
        var file = BusinessFile.Create(
            OfficeId,
            ClientId,
            BusinessFileActorKind.OfficeMember,
            ActorId,
            Original() with
            {
                StorageKey = " business-files/original.xml ",
                OriginalFileName = " nota.xml ",
                ContentType = " application/xml ",
            },
            Now);

        Assert.Equal(BusinessFileStatus.Received, file.Status);
        Assert.Equal(OfficeId, file.OfficeId);
        Assert.Equal(ClientId, file.ClientId);
        Assert.Equal(ActorId, file.UploadedById);
        Assert.Equal(BusinessFileActorKind.OfficeMember, file.UploadedByKind);
        Assert.Equal("business-files/original.xml", file.StorageKey);
        Assert.Equal("nota.xml", file.OriginalFileName);
        Assert.Equal("application/xml", file.ContentType);
        Assert.Equal(512, file.SizeBytes);
        Assert.Equal(new string('a', 64), file.Sha256);
        Assert.Equal(Now, file.CreatedAt);
        Assert.Equal(Now, file.UpdatedAt);
        Assert.Empty(file.Analyses);
        Assert.Empty(file.Artifacts);
        Assert.Empty(file.References);
    }

    [Fact]
    public void Fiscal_references_are_append_only_normalized_and_idempotent()
    {
        var file = Create();
        file.Queue(Now.AddMinutes(1));
        var analysis = file.BeginAnalysis("NFeXmlHandler", "1.3.0", Now.AddMinutes(2));
        file.CompleteAnalysis(
            analysis.Id,
            "NF-e",
            "4.00",
            [],
            Now.AddMinutes(3));
        var data = new BusinessFileReferenceData(
            " nfe_access_key ",
            new string('A', 64),
            BusinessFileReferenceRole.PrimaryDocument);

        var first = file.RegisterReferences([data, data], Now.AddMinutes(4));
        var second = file.RegisterReferences([data], Now.AddMinutes(5));

        var reference = Assert.Single(first);
        Assert.Empty(second);
        Assert.Single(file.References);
        Assert.Equal("NFE_ACCESS_KEY", reference.Scheme);
        Assert.Equal(new string('a', 64), reference.ValueHash);
        Assert.Equal(BusinessFileReferenceRole.PrimaryDocument, reference.Role);
    }

    [Fact]
    public void Analysis_records_handler_layout_and_structured_findings()
    {
        var file = Create();
        file.Queue(Now.AddMinutes(1));
        var analysis = file.BeginAnalysis(" NFeXmlHandler ", " 1.0.0 ", Now.AddMinutes(2));

        file.CompleteAnalysis(
            analysis.Id,
            " NFe ",
            " 4.00 ",
            [
                new BusinessFileFindingData(
                    " NFE_TOTAL_DIVERGENT ",
                    BusinessFileFindingSeverity.Divergence,
                    " O total informado diverge da soma dos itens. ",
                    " /nfeProc/NFe/infNFe/total ",
                    " Revise os valores antes de importar. "),
                new BusinessFileFindingData(
                    "NFE_INFORMATION",
                    BusinessFileFindingSeverity.Information,
                    "Documento reconhecido.",
                    " ",
                    null),
            ],
            Now.AddMinutes(3));

        Assert.Equal(BusinessFileStatus.Completed, file.Status);
        Assert.Equal("NFe", file.DetectedFormat);
        Assert.Equal("4.00", file.DetectedLayoutVersion);
        Assert.Equal("NFeXmlHandler", analysis.HandlerName);
        Assert.Equal("1.0.0", analysis.HandlerVersion);
        Assert.Equal(BusinessFileAnalysisStatus.Succeeded, analysis.Status);
        Assert.Equal(Now.AddMinutes(2), analysis.StartedAt);
        Assert.Equal(Now.AddMinutes(3), analysis.CompletedAt);
        var finding = analysis.Findings.First();
        Assert.Equal(analysis.Id, finding.AnalysisId);
        Assert.Equal("NFE_TOTAL_DIVERGENT", finding.Code);
        Assert.Equal(BusinessFileFindingSeverity.Divergence, finding.Severity);
        Assert.Equal("/nfeProc/NFe/infNFe/total", finding.Location);
        Assert.Equal("Revise os valores antes de importar.", finding.Suggestion);
        Assert.Null(analysis.Findings.Last().Location);
    }

    [Fact]
    public void Reanalysis_preserves_previous_result_and_rejects_concurrent_execution()
    {
        var file = Create();
        file.Queue(Now.AddMinutes(1));
        var first = file.BeginAnalysis("NFeXmlHandler", "1.0.0", Now.AddMinutes(2));
        file.CompleteAnalysis(
            first.Id,
            "NF-e",
            "4.00",
            [
                new BusinessFileFindingData(
                    "NFE_DOCUMENT_IDENTIFIED",
                    BusinessFileFindingSeverity.Information,
                    "Primeira leitura."),
            ],
            Now.AddMinutes(3));

        file.QueueForReanalysis(Now.AddMinutes(4));
        Assert.Equal(BusinessFileStatus.Queued, file.Status);
        Assert.Equal(Now.AddMinutes(4), file.UpdatedAt);
        Assert.Single(file.Analyses);

        var second = file.BeginAnalysis("NFeXmlHandler", "1.1.0", Now.AddMinutes(5));
        Assert.Throws<DomainConflictException>(
            () => file.QueueForReanalysis(Now.AddMinutes(6)));
        file.CompleteAnalysis(
            second.Id,
            "NF-e",
            "4.00",
            [
                new BusinessFileFindingData(
                    "NFE_DOCUMENT_IDENTIFIED",
                    BusinessFileFindingSeverity.Information,
                    "Leitura atualizada."),
            ],
            Now.AddMinutes(6));

        Assert.Equal(2, file.Analyses.Count);
        Assert.Equal("1.0.0", first.HandlerVersion);
        Assert.Equal("Primeira leitura.", Assert.Single(first.Findings).Message);
        Assert.Equal("1.1.0", second.HandlerVersion);
        Assert.Equal("Leitura atualizada.", Assert.Single(second.Findings).Message);
    }

    [Fact]
    public void Reanalysis_requires_a_finished_previous_execution()
    {
        var received = Create();
        Assert.Throws<DomainConflictException>(
            () => received.QueueForReanalysis(Now.AddMinutes(1)));

        var queued = Create();
        queued.Queue(Now.AddMinutes(1));
        Assert.Throws<DomainConflictException>(
            () => queued.QueueForReanalysis(Now.AddMinutes(2)));

        var processing = Create();
        processing.Queue(Now.AddMinutes(1));
        processing.BeginAnalysis("Handler", "1.0.0", Now.AddMinutes(2));
        Assert.Throws<DomainConflictException>(
            () => processing.QueueForReanalysis(Now.AddMinutes(3)));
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
        Assert.Equal(Now.AddMinutes(2), unsupportedAnalysis.CompletedAt);

        var failed = Create();
        var failedAnalysis = failed.BeginAnalysis(
            "NFeXmlHandler",
            "1.0.0",
            Now.AddMinutes(1));
        failed.FailAnalysis(
            failedAnalysis.Id,
            " O conteúdo não pôde ser analisado. ",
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
            Artifact() with
            {
                StorageKey = " business-files/report.json ",
                FileName = " relatorio.json ",
                ContentType = " application/json ",
                Sha256 = new string('B', 64),
            },
            Now.AddMinutes(3));

        Assert.Equal(file.Id, artifact.BusinessFileId);
        Assert.Equal(BusinessFileArtifactType.AnalysisReport, artifact.Type);
        Assert.Equal(analysis.Id, artifact.AnalysisId);
        Assert.Equal("business-files/report.json", artifact.StorageKey);
        Assert.Equal("relatorio.json", artifact.FileName);
        Assert.Equal("application/json", artifact.ContentType);
        Assert.Equal(128, artifact.SizeBytes);
        Assert.Equal(new string('b', 64), artifact.Sha256);
        Assert.Equal(Now.AddMinutes(3), artifact.CreatedAt);
        Assert.Single(file.Artifacts);
    }

    [Fact]
    public void Creation_rejects_invalid_identity_actor_and_file()
    {
        Assert.Throws<DomainValidationException>(() => Create(officeId: Guid.Empty));
        Assert.Throws<DomainValidationException>(() => Create(clientId: Guid.Empty));
        Assert.Throws<DomainValidationException>(() => Create(actorId: Guid.Empty));
        Assert.Throws<DomainValidationException>(
            () => Create(actorKind: (BusinessFileActorKind)999));
        Assert.Throws<DomainValidationException>(
            () => Create(data: Original() with { StorageKey = "" }));
        Assert.Throws<DomainValidationException>(
            () => Create(data: Original() with { OriginalFileName = "" }));
        Assert.Throws<DomainValidationException>(
            () => Create(data: Original() with { ContentType = "" }));
        Assert.Throws<DomainValidationException>(
            () => Create(data: Original() with { SizeBytes = 0 }));
        Assert.Throws<DomainValidationException>(
            () => Create(data: Original() with { Sha256 = "not-a-hash" }));
        Assert.Throws<DomainValidationException>(
            () => Create(data: Original() with { StorageKey = new string('x', 501) }));
        Assert.Throws<DomainValidationException>(
            () => Create(data: Original() with { OriginalFileName = new string('x', 256) }));
        Assert.Throws<DomainValidationException>(
            () => Create(data: Original() with { ContentType = new string('x', 101) }));
    }

    [Fact]
    public void Invalid_state_transitions_and_analysis_identity_are_rejected()
    {
        var file = Create();
        file.Queue(Now.AddMinutes(1));
        Assert.Throws<DomainConflictException>(() => file.Queue(Now.AddMinutes(2)));

        var analysis = file.BeginAnalysis("NFeXmlHandler", "1.0.0", Now.AddMinutes(2));
        Assert.Throws<DomainConflictException>(
            () => file.BeginAnalysis("OtherHandler", "1.0.0", Now.AddMinutes(3)));
        Assert.Throws<DomainNotFoundException>(
            () => file.CompleteAnalysis(
                Guid.NewGuid(),
                "NFe",
                "4.00",
                [],
                Now.AddMinutes(3)));

        file.MarkUnsupported(analysis.Id, Now.AddMinutes(3));
        Assert.Throws<DomainConflictException>(
            () => file.FailAnalysis(
                analysis.Id,
                "Falha tardia.",
                Now.AddMinutes(4)));
        Assert.Throws<DomainNotFoundException>(
            () => file.AddArtifact(
                Guid.NewGuid(),
                BusinessFileArtifactType.AnalysisReport,
                Artifact(),
                Now.AddMinutes(4)));
    }

    [Fact]
    public void Analysis_validates_handler_result_and_time()
    {
        Assert.Throws<DomainValidationException>(
            () => Create().BeginAnalysis("", "1.0.0", Now));
        Assert.Throws<DomainValidationException>(
            () => Create().BeginAnalysis("Handler", "", Now));
        Assert.Throws<DomainValidationException>(
            () => Create().BeginAnalysis(new string('x', 121), "1.0.0", Now));
        Assert.Throws<DomainValidationException>(
            () => Create().BeginAnalysis("Handler", new string('x', 41), Now));

        var early = Create();
        var earlyAnalysis = early.BeginAnalysis("Handler", "1.0.0", Now);
        Assert.Throws<DomainValidationException>(
            () => early.MarkUnsupported(earlyAnalysis.Id, Now.AddSeconds(-1)));

        var invalidResult = Create();
        var invalidResultAnalysis = invalidResult.BeginAnalysis("Handler", "1.0.0", Now);
        Assert.Throws<DomainValidationException>(
            () => invalidResult.CompleteAnalysis(
                invalidResultAnalysis.Id,
                "",
                "1.0",
                [],
                Now.AddMinutes(1)));

        var invalidVersion = Create();
        var invalidVersionAnalysis = invalidVersion.BeginAnalysis("Handler", "1.0.0", Now);
        Assert.Throws<DomainValidationException>(
            () => invalidVersion.CompleteAnalysis(
                invalidVersionAnalysis.Id,
                "Format",
                new string('x', 41),
                [],
                Now.AddMinutes(1)));

        var invalidFailure = Create();
        var invalidFailureAnalysis = invalidFailure.BeginAnalysis("Handler", "1.0.0", Now);
        Assert.Throws<DomainValidationException>(
            () => invalidFailure.FailAnalysis(
                invalidFailureAnalysis.Id,
                "",
                Now.AddMinutes(1)));
    }

    [Fact]
    public void Finding_validates_code_severity_message_and_lengths()
    {
        AssertInvalidFinding(
            new BusinessFileFindingData(
                "",
                BusinessFileFindingSeverity.Error,
                "Mensagem."));
        AssertInvalidFinding(
            new BusinessFileFindingData(
                "CODE",
                (BusinessFileFindingSeverity)999,
                "Mensagem."));
        AssertInvalidFinding(
            new BusinessFileFindingData(
                "CODE",
                BusinessFileFindingSeverity.Error,
                ""));
        AssertInvalidFinding(
            new BusinessFileFindingData(
                new string('x', 81),
                BusinessFileFindingSeverity.Error,
                "Mensagem."));
        AssertInvalidFinding(
            new BusinessFileFindingData(
                "CODE",
                BusinessFileFindingSeverity.Error,
                new string('x', 2001)));
        AssertInvalidFinding(
            new BusinessFileFindingData(
                "CODE",
                BusinessFileFindingSeverity.Error,
                "Mensagem.",
                new string('x', 501)));
        AssertInvalidFinding(
            new BusinessFileFindingData(
                "CODE",
                BusinessFileFindingSeverity.Error,
                "Mensagem.",
                null,
                new string('x', 2001)));
    }

    [Fact]
    public void Artifact_validates_type_and_storage_metadata()
    {
        var file = Create();
        var analysis = file.BeginAnalysis("Handler", "1.0.0", Now);
        file.MarkUnsupported(analysis.Id, Now.AddMinutes(1));

        Assert.Throws<DomainValidationException>(
            () => file.AddArtifact(
                analysis.Id,
                (BusinessFileArtifactType)999,
                Artifact(),
                Now.AddMinutes(2)));
        Assert.Throws<DomainValidationException>(
            () => file.AddArtifact(
                analysis.Id,
                BusinessFileArtifactType.AnalysisReport,
                Artifact() with { StorageKey = "" },
                Now.AddMinutes(2)));
        Assert.Throws<DomainValidationException>(
            () => file.AddArtifact(
                analysis.Id,
                BusinessFileArtifactType.AnalysisReport,
                Artifact() with { Sha256 = "invalid" },
                Now.AddMinutes(2)));
        Assert.Throws<DomainValidationException>(
            () => file.AddArtifact(
                analysis.Id,
                BusinessFileArtifactType.AnalysisReport,
                Artifact() with { FileName = new string('x', 256) },
                Now.AddMinutes(2)));
        Assert.Throws<DomainValidationException>(
            () => file.AddArtifact(
                analysis.Id,
                BusinessFileArtifactType.AnalysisReport,
                Artifact() with { ContentType = new string('x', 101) },
                Now.AddMinutes(2)));
    }

    private static void AssertInvalidFinding(BusinessFileFindingData finding)
    {
        var file = Create();
        var analysis = file.BeginAnalysis("Handler", "1.0.0", Now);
        Assert.Throws<DomainValidationException>(
            () => file.CompleteAnalysis(
                analysis.Id,
                "Format",
                "1.0",
                [finding],
                Now.AddMinutes(1)));
    }

    private static BusinessFile Create(
        Guid? officeId = null,
        Guid? clientId = null,
        Guid? actorId = null,
        BusinessFileActorKind actorKind = BusinessFileActorKind.OfficeMember,
        StoredBusinessFileData? data = null) =>
        BusinessFile.Create(
            officeId ?? OfficeId,
            clientId ?? ClientId,
            actorKind,
            actorId ?? ActorId,
            data ?? Original(),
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

