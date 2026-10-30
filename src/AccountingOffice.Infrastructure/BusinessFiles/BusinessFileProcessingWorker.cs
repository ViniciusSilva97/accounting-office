using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.BusinessFiles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Infrastructure.BusinessFiles;

public sealed class BusinessFileProcessingWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<BusinessFileProcessingOptions> options,
    ILogger<BusinessFileProcessingWorker> logger) : BackgroundService
{
    private readonly BusinessFileProcessingOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            logger.LogInformation("Processamento assíncrono de arquivos desabilitado.");
            return;
        }

        await ProcessPendingAsync(stoppingToken);
        var interval = TimeSpan.FromSeconds(
            Math.Clamp(_options.PollIntervalSeconds, 1, 300));
        using var timer = new PeriodicTimer(interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await ProcessPendingAsync(stoppingToken);
        }
    }

    private async Task ProcessPendingAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<Guid> fileIds;
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            fileIds = await scope.ServiceProvider
                .GetRequiredService<IBusinessFileRepository>()
                .ListQueuedIdsAsync(_options.BatchSize, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Não foi possível consultar a fila de arquivos; o worker tentará novamente.");
            return;
        }

        foreach (var fileId in fileIds)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider
                    .GetRequiredService<ProcessBusinessFileHandler>()
                    .HandleAsync(fileId, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    exception,
                    "O arquivo {BusinessFileId} permaneceu na fila após falha de processamento.",
                    fileId);
            }
        }
    }
}
