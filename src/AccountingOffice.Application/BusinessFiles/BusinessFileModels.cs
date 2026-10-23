using AccountingOffice.Domain.BusinessFiles;

namespace AccountingOffice.Application.BusinessFiles;

public sealed record BusinessFileUpload(
    Stream Content,
    string FileName,
    string ContentType);

public sealed record UploadBusinessFileCommand(
    Guid ActorId,
    Guid ClientId,
    BusinessFileUpload Upload);

public sealed record UploadPortalBusinessFileCommand(
    Guid ClientId,
    Guid ContactId,
    BusinessFileUpload Upload);

public sealed record ReanalyzeBusinessFileCommand(
    Guid ActorId,
    Guid ClientId,
    Guid FileId);

public sealed record SearchBusinessFilesQuery(
    string? Term = null,
    BusinessFileStatus? Status = null,
    string? DetectedFormat = null,
    DateOnly? SentFrom = null,
    DateOnly? SentTo = null,
    int Page = 1,
    int PageSize = 20);

public sealed record BusinessFileFindingSnapshot(
    string Code,
    BusinessFileFindingSeverity Severity,
    string Message,
    string? Location,
    string? Suggestion);

public sealed record BusinessFileAnalysisSnapshot(
    Guid Id,
    string HandlerName,
    string HandlerVersion,
    BusinessFileAnalysisStatus Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    string? FailureSummary,
    IReadOnlyList<BusinessFileFindingSnapshot> Findings);

public sealed record BusinessFileSnapshot(
    Guid Id,
    Guid ClientId,
    string OriginalFileName,
    string ContentType,
    long SizeBytes,
    string Sha256,
    BusinessFileStatus Status,
    string? DetectedFormat,
    string? DetectedLayoutVersion,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<BusinessFileAnalysisSnapshot> Analyses);

public sealed record BusinessFileUploadResult(
    BusinessFileSnapshot File,
    bool WasDuplicate);

public sealed record BusinessFileSearchPage(
    IReadOnlyList<BusinessFileSnapshot> Items,
    int TotalCount,
    int Page,
    int PageSize)
{
    public int TotalPages => TotalCount == 0
        ? 1
        : (int)Math.Ceiling(TotalCount / (double)PageSize);

    public bool HasPreviousPage => Page > 1;
    public bool HasNextPage => Page < TotalPages;
}

public sealed record BusinessFileDownload(
    Stream Content,
    string FileName,
    string ContentType);

public static class BusinessFileSnapshotFactory
{
    public static BusinessFileSnapshot Create(BusinessFile file) =>
        new(
            file.Id,
            file.ClientId,
            file.OriginalFileName,
            file.ContentType,
            file.SizeBytes,
            file.Sha256,
            file.Status,
            file.DetectedFormat,
            file.DetectedLayoutVersion,
            file.CreatedAt,
            file.UpdatedAt,
            file.Analyses
                .OrderByDescending(analysis => analysis.StartedAt)
                .Select(analysis => new BusinessFileAnalysisSnapshot(
                    analysis.Id,
                    analysis.HandlerName,
                    analysis.HandlerVersion,
                    analysis.Status,
                    analysis.StartedAt,
                    analysis.CompletedAt,
                    analysis.FailureSummary,
                    analysis.Findings
                        .Select(finding => new BusinessFileFindingSnapshot(
                            finding.Code,
                            finding.Severity,
                            finding.Message,
                            finding.Location,
                            finding.Suggestion))
                        .ToArray()))
                .ToArray());
}

