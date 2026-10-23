using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Infrastructure.Search;

public sealed class SearchIndexWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<MeilisearchOptions> options,
    ILogger<SearchIndexWorker> logger) : BackgroundService
{
    private readonly MeilisearchOptions _options = options.Value;
    private bool _initialSyncCompleted;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            logger.LogInformation("Sincronização do índice de pesquisa desabilitada neste ambiente.");
            return;
        }

        await TryInitialSyncAsync(stoppingToken);
        var interval = TimeSpan.FromSeconds(Math.Clamp(_options.SyncIntervalSeconds, 2, 300));
        using var timer = new PeriodicTimer(interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            if (!_initialSyncCompleted)
            {
                await TryInitialSyncAsync(stoppingToken);
            }

            await ProcessPendingAsync(stoppingToken);
        }
    }

    private async Task TryInitialSyncAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<SearchIndexSynchronizer>()
                .RebuildAsync(cancellationToken);
            _initialSyncCompleted = true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Meilisearch ainda não está disponível. A aplicação continuará e tentará pelo outbox.");
        }
    }

    private async Task ProcessPendingAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<SearchIndexSynchronizer>()
                .ProcessPendingAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "O ciclo de sincronização da pesquisa falhou sem interromper o sistema.");
        }
    }
}
