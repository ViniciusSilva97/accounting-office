namespace AccountingOffice.Application.BusinessFiles;

public sealed record BusinessFilePreviewField(
    string Label,
    string Value,
    bool Emphasized = false);

public sealed record BusinessFilePreviewSection(
    string Title,
    IReadOnlyList<BusinessFilePreviewField> Fields);

public sealed record BusinessFilePreviewTable(
    string Title,
    IReadOnlyList<string> Columns,
    IReadOnlyList<IReadOnlyList<string>> Rows,
    string? Note = null);

public sealed record BusinessFilePreview(
    string DocumentType,
    string Title,
    string Subtitle,
    string BuilderName,
    string BuilderVersion,
    IReadOnlyList<BusinessFilePreviewSection> Sections,
    IReadOnlyList<BusinessFilePreviewTable> Tables,
    string Disclaimer,
    string PrintVariant = "standard");

public sealed record BusinessFilePreviewInput(
    string FileName,
    string ContentType,
    Stream Content);

public interface IBusinessFilePreviewBuilder
{
    string Name { get; }
    string Version { get; }
    int Priority { get; }

    bool CanBuild(BusinessFileProbe probe);

    Task<BusinessFilePreview> BuildAsync(
        BusinessFilePreviewInput input,
        CancellationToken cancellationToken);
}

