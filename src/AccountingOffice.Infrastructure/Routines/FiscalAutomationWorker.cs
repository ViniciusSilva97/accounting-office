using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Infrastructure.Routines;

public sealed class FiscalAutomationWorker(IServiceScopeFactory scopes, IOptions<FiscalAutomationOptions> options,
    ILogger<FiscalAutomationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.PollIntervalSeconds));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var processor = scope.ServiceProvider.GetRequiredService<FiscalAutomationProcessor>();
                foreach (var id in await processor.ListCandidatesAsync(stoppingToken))
                {
                    try
                    {
                        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                        timeout.CancelAfter(TimeSpan.FromMinutes(1));
                        await processor.ProcessAsync(id, timeout.Token);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { throw; }
                    catch (Exception) { logger.LogWarning("Automação fiscal {PolicyId} interrompida; confira o estado persistido.", id); }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { throw; }
            catch (Exception) { logger.LogWarning("Consulta da automação fiscal indisponível; nova consulta no próximo ciclo."); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
