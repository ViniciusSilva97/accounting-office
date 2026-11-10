using AccountingOffice.Infrastructure.Search;
using Meilisearch;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Api;

public sealed class MeilisearchHealthCheck(
    MeilisearchClient client,
    IOptions<MeilisearchOptions> options) : IHealthCheck
{
    public const string RegistrationName = "meilisearch";

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        if (!options.Value.Enabled)
        {
            return HealthCheckResult.Healthy("Pesquisa desabilitada neste ambiente.");
        }

        try
        {
            return await client.IsHealthyAsync(cancellationToken)
                ? HealthCheckResult.Healthy("Meilisearch disponível.")
                : HealthCheckResult.Degraded("Meilisearch indisponível; funções principais preservadas.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            return HealthCheckResult.Degraded(
                "Meilisearch indisponível; funções principais preservadas.",
                exception);
        }
    }
}
