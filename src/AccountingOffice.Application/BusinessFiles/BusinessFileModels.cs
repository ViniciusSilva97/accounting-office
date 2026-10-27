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
    IReadOnlyList<BusinessFileAnalysisSnapshot> Analyses)
{
    public IReadOnlyList<BusinessFileRelationSnapshot> Relations { get; init; } = [];
}

public enum BusinessFileRelationKind
{
    SourceDocument,
    RelatedEvent,
}

public sealed record BusinessFileRelationSnapshot(
    Guid FileId,
    string OriginalFileName,
    string? DetectedFormat,
    BusinessFileRelationKind Kind);

public sealed record BusinessFileUploadResult(
    BusinessFileSnapshot File,
    bool WasDuplicate);

public sealed record BusinessFileDownload(
    Stream Content,
    string FileName,
    string ContentType);

public static class BusinessFileSnapshotFactory
{
    public static BusinessFileSnapshot Create(BusinessFile file) => Create(file, []);

    public static IReadOnlyList<BusinessFileSnapshot> CreateForClient(
        IReadOnlyCollection<BusinessFile> files)
    {
        var relations = files.ToDictionary(
            file => file.Id,
            _ => new List<BusinessFileRelationSnapshot>());
        var primaryReferences = files
            .SelectMany(file => file.References
                .Where(reference => reference.Role == BusinessFileReferenceRole.PrimaryDocument)
                .Select(reference => new { File = file, Reference = reference }))
            .ToLookup(
                item => (
                    item.File.OfficeId,
                    item.File.ClientId,
                    item.Reference.Scheme,
                    item.Reference.ValueHash),
                item => item.File);

        foreach (var source in files)
        {
            foreach (var reference in source.References.Where(
                         item => item.Role == BusinessFileReferenceRole.RelatedDocument))
            {
                foreach (var target in primaryReferences[(
                             source.OfficeId,
                             source.ClientId,
                             reference.Scheme,
                             reference.ValueHash)])
                {
                    if (target.Id == source.Id)
                    {
                        continue;
                    }

                    AddRelation(
                        relations[source.Id],
                        target,
                        BusinessFileRelationKind.SourceDocument);
                    AddRelation(
                        relations[target.Id],
                        source,
                        BusinessFileRelationKind.RelatedEvent);
                }
            }
        }

        return files
            .Select(file => Create(file, relations[file.Id]))
            .ToArray();
    }

    private static BusinessFileSnapshot Create(
        BusinessFile file,
        IReadOnlyList<BusinessFileRelationSnapshot> relations) =>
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
                .ToArray())
        {
            Relations = relations,
        };

    private static void AddRelation(
        ICollection<BusinessFileRelationSnapshot> relations,
        BusinessFile target,
        BusinessFileRelationKind kind)
    {
        if (relations.Any(item => item.FileId == target.Id && item.Kind == kind))
        {
            return;
        }

        relations.Add(
            new BusinessFileRelationSnapshot(
                target.Id,
                target.OriginalFileName,
                target.DetectedFormat,
                kind));
    }
}

