using AccountingOffice.Domain.BusinessFiles;

namespace AccountingOffice.Application.BusinessFiles;

public sealed record BusinessFileProbe(
    string FileName,
    string ContentType,
    long SizeBytes,
    ReadOnlyMemory<byte> Prefix);

public sealed record BusinessFileDetection(
    string Format,
    string LayoutVersion,
    decimal Confidence,
    string Reason);

public sealed record BusinessFileAnalysisInput(
    Guid BusinessFileId,
    Stream Content,
    BusinessFileDetection Detection);

public sealed record BusinessFileAnalysisResult(
    IReadOnlyCollection<BusinessFileFindingData> Findings,
    IReadOnlyCollection<BusinessFileReferenceData>? References = null);

public sealed record BusinessFileGenerationRequest(
    Guid BusinessFileId,
    string ArtifactPurpose,
    IReadOnlyDictionary<string, string> Parameters);

public sealed record BusinessFileGeneratedArtifact(
    Stream Content,
    string FileName,
    string ContentType);

public interface IBusinessFileHandler
{
    string Name { get; }
    string Version { get; }
    int Priority { get; }

    bool CanHandle(BusinessFileProbe probe);

    Task<BusinessFileDetection> DetectAsync(
        BusinessFileProbe probe,
        CancellationToken cancellationToken);

    Task<BusinessFileAnalysisResult> AnalyzeAsync(
        BusinessFileAnalysisInput input,
        CancellationToken cancellationToken);

    Task<BusinessFileGeneratedArtifact?> GenerateAsync(
        BusinessFileGenerationRequest request,
        CancellationToken cancellationToken);
}

