using AccountingOffice.Application.Search;
using Meilisearch;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Infrastructure.Search;

public sealed class MeilisearchSystemSearchIndex(
    MeilisearchClient client,
    IOptions<MeilisearchOptions> options,
    ILogger<MeilisearchSystemSearchIndex> logger) : ISystemSearchIndex
{
    private readonly MeilisearchOptions _options = options.Value;

    public async Task EnsureConfiguredAsync(CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
        {
            return;
        }

        await EnsureIndexExistsAsync(cancellationToken);
        var index = client.Index(_options.IndexUid);
        var settings = new Settings
        {
            SearchableAttributes = ["title", "subtitle", "keywords", "status"],
            DisplayedAttributes =
            [
                "entityType",
                "entityId",
                "clientId",
                "title",
                "subtitle",
                "status",
                "url",
            ],
            FilterableAttributes = new[] { "officeId", "clientId", "entityType", "status" }
                .Select(attribute => (FilterableAttribute)attribute),
            SortableAttributes = ["updatedAt"],
            RankingRules =
            [
                "words",
                "typo",
                "proximity",
                "attribute",
                "sort",
                "exactness",
                "updatedAt:desc",
            ],
            Synonyms = new Dictionary<string, IEnumerable<string>>(StringComparer.OrdinalIgnoreCase)
            {
                ["nfe"] = ["nf-e", "nota fiscal eletrônica"],
                ["nfce"] = ["nfc-e", "nota fiscal de consumidor eletrônica"],
                ["folha"] = ["folha de pagamento", "payroll"],
            },
        };

        var task = await index.UpdateSettingsAsync(settings, cancellationToken);
        await WaitForSuccessfulTaskAsync(task.TaskUid, cancellationToken);
    }

    private async Task EnsureIndexExistsAsync(CancellationToken cancellationToken)
    {
        try
        {
            await client.GetIndexAsync(_options.IndexUid, cancellationToken);
        }
        catch (MeilisearchApiError exception) when (
            string.Equals(exception.Code, "index_not_found", StringComparison.Ordinal))
        {
            try
            {
                var task = await client.CreateIndexAsync(
                    _options.IndexUid,
                    "id",
                    cancellationToken);
                await WaitForSuccessfulTaskAsync(task.TaskUid, cancellationToken);
            }
            catch (MeilisearchApiError createException) when (
                string.Equals(
                    createException.Code,
                    "index_already_exists",
                    StringComparison.Ordinal))
            {
                // Outra instância criou o índice entre a leitura e a criação.
            }
        }
    }

    public async Task UpsertAsync(
        IReadOnlyCollection<SearchIndexDocument> documents,
        CancellationToken cancellationToken)
    {
        if (!_options.Enabled || documents.Count == 0)
        {
            return;
        }

        var index = client.Index(_options.IndexUid);
        var task = await index.AddDocumentsAsync(documents, "id", cancellationToken);
        await WaitForSuccessfulTaskAsync(task.TaskUid, cancellationToken);
    }

    public async Task<SearchIndexResponse> SearchAsync(
        string term,
        SearchEntityType? entityType,
        SearchScope scope,
        int offset,
        int limit,
        CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
        {
            return Unavailable("A pesquisa está desabilitada neste ambiente.");
        }

        try
        {
            var filter = BuildFilter(scope, entityType);
            var result = await client.Index(_options.IndexUid)
                .SearchAsync<SearchIndexDocument>(
                    term,
                    new SearchQuery
                    {
                        Offset = offset,
                        Limit = limit,
                        Filter = filter,
                    },
                    cancellationToken);

            var hits = result.Hits
                .Select(ToHit)
                .Where(hit => hit is not null)
                .Cast<SearchHit>()
                .ToArray();
            var totalCount = result is SearchResult<SearchIndexDocument> page
                ? page.EstimatedTotalHits
                : hits.Length;
            return new SearchIndexResponse(hits, totalCount, true);
        }
        catch (Exception exception) when (IsAvailabilityFailure(exception, cancellationToken))
        {
            logger.LogWarning(exception, "Meilisearch indisponível durante a pesquisa global.");
            return Unavailable(
                "A pesquisa está temporariamente indisponível. As demais funções continuam operando.");
        }
    }

    private static string BuildFilter(SearchScope scope, SearchEntityType? entityType)
    {
        var clients = string.Join(", ", scope.ClientIds.Select(id => $"\"{id:D}\""));
        var filter = $"officeId = \"{scope.OfficeId:D}\" AND clientId IN [{clients}]";
        return entityType is null
            ? filter
            : $"{filter} AND entityType = \"{entityType}\"";
    }

    private static SearchHit? ToHit(SearchIndexDocument document)
    {
        if (!Enum.TryParse<SearchEntityType>(document.EntityType, out var entityType)
            || !Guid.TryParse(document.EntityId, out var entityId)
            || !Guid.TryParse(document.ClientId, out var clientId))
        {
            return null;
        }

        return new SearchHit(
            entityType,
            entityId,
            clientId,
            document.Title,
            document.Subtitle,
            document.Status,
            document.Url);
    }

    private static SearchIndexResponse Unavailable(string reason) =>
        new([], 0, false, reason);

    private async Task WaitForSuccessfulTaskAsync(
        int taskUid,
        CancellationToken cancellationToken)
    {
        var completed = await client.WaitForTaskAsync(
            taskUid,
            timeoutMs: 30_000,
            cancellationToken: cancellationToken);
        if (completed.Status == TaskInfoStatus.Succeeded)
        {
            return;
        }

        var error = completed.Error is { Count: > 0 }
            ? string.Join("; ", completed.Error.Values)
            : completed.Status.ToString();
        throw new InvalidOperationException(
            $"A tarefa {taskUid} do Meilisearch não foi concluída: {error}");
    }

    private static bool IsAvailabilityFailure(
        Exception exception,
        CancellationToken cancellationToken) =>
        exception is HttpRequestException
            or MeilisearchCommunicationError
            or MeilisearchApiError
        || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested);
}
