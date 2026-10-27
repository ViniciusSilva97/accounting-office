using System.Text.Json.Serialization;

namespace AccountingOffice.Application.Search;

public enum SearchEntityType
{
    Client,
    ServiceRequest,
    ClientDocument,
    BusinessFile,
}

public sealed record GlobalSearchQuery(
    string? Term,
    SearchEntityType? EntityType = null,
    int Page = 1,
    int PageSize = 20);

public sealed record SearchScope(
    Guid OfficeId,
    IReadOnlyCollection<Guid> ClientIds);

public sealed record SearchEntityReference(
    SearchEntityType EntityType,
    Guid EntityId);

public sealed record SearchIndexDocument(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("officeId")] string OfficeId,
    [property: JsonPropertyName("clientId")] string ClientId,
    [property: JsonPropertyName("entityType")] string EntityType,
    [property: JsonPropertyName("entityId")] string EntityId,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("subtitle")] string Subtitle,
    [property: JsonPropertyName("keywords")] string Keywords,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("updatedAt")] long UpdatedAt,
    [property: JsonPropertyName("url")] string Url);

public sealed record SearchHit(
    SearchEntityType EntityType,
    Guid EntityId,
    Guid ClientId,
    string Title,
    string Subtitle,
    string Status,
    string Url);

public sealed record SearchIndexResponse(
    IReadOnlyList<SearchHit> Hits,
    int TotalCount,
    bool IsAvailable,
    string? UnavailableReason = null);

public sealed record GlobalSearchPage(
    IReadOnlyList<SearchHit> Items,
    int TotalCount,
    int Page,
    int PageSize,
    bool IsAvailable,
    string? UnavailableReason)
{
    public int TotalPages => TotalCount == 0
        ? 1
        : (int)Math.Ceiling(TotalCount / (double)PageSize);

    public bool HasPreviousPage => Page > 1;
    public bool HasNextPage => Page < TotalPages;
}
