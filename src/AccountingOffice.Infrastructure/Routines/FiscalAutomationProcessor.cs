using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Infrastructure.Routines;

public sealed class FiscalAutomationProcessor(IServiceScopeFactory scopes, IOptions<FiscalAutomationOptions> options)
{
    public async Task<IReadOnlyList<Guid>> ListCandidatesAsync(CancellationToken ct)
    {
        if (!options.Value.Enabled) return [];
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<FiscalAutomationEngine>().CandidatesAsync(options.Value.BatchSize, ct);
    }
    public async Task<bool> ProcessAsync(Guid policyId, CancellationToken ct)
    {
        if (!options.Value.Enabled) return false;
        Guid? attemptId;
        await using (var scope = scopes.CreateAsyncScope())
            attemptId = await scope.ServiceProvider.GetRequiredService<FiscalAutomationEngine>().ClaimAsync(policyId, ct);
        if (attemptId is null) return false;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<FiscalAutomationEngine>().ExecuteAsync(attemptId.Value, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            // New scope after rollback; if unavailable, the persisted lease is recovered after expiry.
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<FiscalAutomationEngine>().RecordFailureAsync(attemptId.Value, ct);
        }
        return true;
    }
}
