using AccountingOffice.Domain.Identity;
using AccountingOffice.Infrastructure.Search;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Api.Pages.Team;

[Authorize(Policy = "OfficeMember")]
[Authorize(Roles = nameof(TeamRole.Admin))]
public sealed class ServiceStatusModel(
    HealthCheckService checks,
    IOptions<MeilisearchOptions> search) : PageModel
{
    public string DatabaseStatus { get; private set; } = string.Empty;
    public string SearchStatus { get; private set; } = string.Empty;

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        var report = await checks.CheckHealthAsync(
            registration => registration.Name is DatabaseHealthCheck.RegistrationName
                or MeilisearchHealthCheck.RegistrationName,
            cancellationToken);
        DatabaseStatus = StatusOf(report, DatabaseHealthCheck.RegistrationName);
        SearchStatus = search.Value.Enabled
            ? StatusOf(report, MeilisearchHealthCheck.RegistrationName)
            : "Desativada";
    }

    private static string StatusOf(HealthReport report, string name) =>
        report.Entries.TryGetValue(name, out var entry) && entry.Status == HealthStatus.Healthy
            ? "Disponível"
            : "Indisponível";
}
