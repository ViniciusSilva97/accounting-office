namespace AccountingOffice.Api.Video;

public sealed class VideoSessionWorker(IServiceScopeFactory scopes, ILogger<VideoSessionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<VideoSessionCoordinator>().RevalidateAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception)
            {
                // Never log SDP, candidates, TURN credentials or principal claims.
                logger.LogWarning("Não foi possível verificar as chamadas ativas ({ErrorType}).", exception.GetType().Name);
            }
        }
    }
}
