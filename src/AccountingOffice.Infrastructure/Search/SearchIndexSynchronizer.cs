using AccountingOffice.Application.Search;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AccountingOffice.Infrastructure.Search;

public sealed class SearchIndexSynchronizer(
    AccountingOfficeDbContext dbContext,
    ISearchProjectionSource projectionSource,
    ISystemSearchIndex searchIndex,
    ILogger<SearchIndexSynchronizer> logger)
{
    private const int BatchSize = 100;

    public async Task RebuildAsync(CancellationToken cancellationToken)
    {
        await searchIndex.EnsureConfiguredAsync(cancellationToken);
        var documents = await projectionSource.ReadAllAsync(cancellationToken);
        await searchIndex.UpsertAsync(documents, cancellationToken);
        logger.LogInformation(
            "Índice de pesquisa sincronizado com {DocumentCount} registros.",
            documents.Count);
    }

    public async Task<int> ProcessPendingAsync(CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var messages = await dbContext.SearchIndexOutboxMessages
            .Where(message => message.ProcessedAt == null
                && (message.NextAttemptAt == null || message.NextAttemptAt <= now))
            .OrderBy(message => message.OccurredAt)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);
        if (messages.Count == 0)
        {
            return 0;
        }

        var references = messages
            .Select(message => new SearchEntityReference(
                message.EntityType,
                message.EntityId))
            .Distinct()
            .ToArray();

        try
        {
            var documents = await projectionSource.ReadAsync(references, cancellationToken);
            await searchIndex.UpsertAsync(documents, cancellationToken);
            foreach (var message in messages)
            {
                message.MarkProcessed(now);
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            return messages.Count;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Falha controlada ao sincronizar o índice de pesquisa.");
            foreach (var message in messages)
            {
                message.MarkFailed(exception.Message, now);
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            return 0;
        }
    }
}
