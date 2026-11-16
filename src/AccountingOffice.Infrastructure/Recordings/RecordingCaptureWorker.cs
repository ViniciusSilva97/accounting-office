using AccountingOffice.Application.Appointments;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AccountingOffice.Infrastructure.Recordings;

public sealed class RecordingCaptureWorker(IServiceScopeFactory scopes, ILogger<RecordingCaptureWorker> logger, Microsoft.Extensions.Options.IOptions<RecordingCaptureOptions> options) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IAppointmentRecordingCaptureService>().RevalidateAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception) { logger.LogWarning("Não foi possível revalidar as gravações; leases expiram sem renovação."); }
            try { await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }
}
