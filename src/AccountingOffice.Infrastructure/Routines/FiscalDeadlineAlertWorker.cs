using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Infrastructure.Routines;

public sealed class FiscalDeadlineAlertWorker(IServiceScopeFactory scopes,
    IOptions<FiscalDeadlineAlertOptions> options, ILogger<FiscalDeadlineAlertWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
            return;
        await ProcessPendingAsync(stoppingToken);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.PollIntervalSeconds));
        while (await timer.WaitForNextTickAsync(stoppingToken))
            await ProcessPendingAsync(stoppingToken);
    }

    private async Task ProcessPendingAsync(CancellationToken ct)
    {
        IReadOnlyList<Guid> ids;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            ids = await scope.ServiceProvider.GetRequiredService<FiscalDeadlineAlertService>()
                .ListCandidatesAsync(options.Value.BatchSize, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Não foi possível consultar os prazos fiscais para notificação.");
            return;
        }
        foreach (var id in ids)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<FiscalDeadlineAlertService>().ProcessAsync(id, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Não foi possível notificar o prazo da rotina {RoutineId}.", id);
            }
        }
    }
}
