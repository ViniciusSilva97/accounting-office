using System.Globalization;
using AccountingOffice.Application.Offices;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FiscalMetricsModel(IFiscalMetricsQuery query) : PageModel
{
    public FiscalMetricsSnapshot State { get; private set; } = null!;
    public string Competencia => State.Period.ToString("yyyy-MM", CultureInfo.InvariantCulture);
    public string SampledAt => TimeZoneInfo.ConvertTime(State.SampledAt, OfficeTimeZoneResolver.Resolve(State.TimezoneId))
        .ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture);
    public string CompletionPercent => State.Totals.CompletionPercent is { } value
        ? value.ToString("N1", CultureInfo.GetCultureInfo("pt-BR")) + "%" : "Sem rotinas iniciadas";
    public string CompliancePercent => State.Sla.CompliancePercent is { } value
        ? value.ToString("N1", CultureInfo.GetCultureInfo("pt-BR")) + "%" : "Sem SLAs encerrados com resultado";
    public async Task OnGetAsync(string? competencia, CancellationToken ct, int pagina = 1)
    {
        if (!ModelState.IsValid) throw new DomainValidationException("Confira os filtros dos indicadores.");
        DateOnly? period = null;
        if (!string.IsNullOrEmpty(competencia))
        {
            if (competencia.Length != 7 || !DateOnly.TryParseExact(competencia + "-01", "yyyy-MM-dd",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                throw new DomainValidationException("Informe a competência no formato ano e mês.");
            period = parsed;
        }
        State = await query.ReadAsync(CurrentUser.TeamMemberId(User), period, pagina, ct);
    }
}
