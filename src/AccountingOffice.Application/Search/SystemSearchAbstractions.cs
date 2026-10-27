namespace AccountingOffice.Application.Search;

public interface ISystemSearchIndex
{
    Task EnsureConfiguredAsync(CancellationToken cancellationToken);

    Task UpsertAsync(
        IReadOnlyCollection<SearchIndexDocument> documents,
        CancellationToken cancellationToken);

    Task<SearchIndexResponse> SearchAsync(
        string term,
        SearchEntityType? entityType,
        SearchScope scope,
        int offset,
        int limit,
        CancellationToken cancellationToken);
}

public interface ISearchProjectionSource
{
    Task<IReadOnlyList<SearchIndexDocument>> ReadAllAsync(
        CancellationToken cancellationToken);

    Task<IReadOnlyList<SearchIndexDocument>> ReadAsync(
        IReadOnlyCollection<SearchEntityReference> references,
        CancellationToken cancellationToken);
}
