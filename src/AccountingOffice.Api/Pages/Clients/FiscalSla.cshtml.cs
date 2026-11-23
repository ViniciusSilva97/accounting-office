using System.Globalization;
using AccountingOffice.Application.Offices;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Routines;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FiscalSlaModel(IFiscalRoutineSlaService service) : PageModel
{
    public FiscalSlaDetail State { get; private set; } = null!;
    public string Competencia { get; private set; } = "";
    public string DeadlineInput => State.Sla is { } sla
        ? TimeZoneInfo.ConvertTime(sla.DueAt, State.TimeZone).ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture) : "";
    public async Task OnGetAsync(Guid id, string? competencia, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new DomainValidationException("Confira a competência.");
        var period = Parse(competencia); Competencia = period.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        State = await service.ReadSlaAsync(CurrentUser.TeamMemberId(User), id, period, ct);
    }
    public async Task<IActionResult> OnPostPlanAsync(Guid id, string? competencia, int version,
        string? deadline, string? timezoneId, string? reason, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new DomainValidationException("Confira os dados do SLA.");
        await service.PlanSlaAsync(CurrentUser.TeamMemberId(User), id, Parse(competencia), version,
            deadline ?? "", timezoneId ?? "", reason ?? "", ct);
        return RedirectToPage(new { id, competencia });
    }
    public async Task<IActionResult> OnPostCancelAsync(Guid id, string? competencia, int version, string? reason, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new DomainValidationException("Confira os dados do cancelamento.");
        await service.CancelSlaAsync(CurrentUser.TeamMemberId(User), id, Parse(competencia), version, reason ?? "", ct);
        return RedirectToPage(new { id, competencia });
    }
    private static DateOnly Parse(string? value) => value?.Length == 7
        && DateOnly.TryParseExact(value + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var period)
            ? period : throw new DomainValidationException("Informe a competência no formato ano e mês.");
    public static string Label(FiscalSlaStatus? status) => status switch
    {
        FiscalSlaStatus.Tracking => "Em prazo", FiscalSlaStatus.Overdue => "Em atraso",
        FiscalSlaStatus.Met => "Cumprido", FiscalSlaStatus.Breached => "Descumprido",
        FiscalSlaStatus.Cancelled => "Cancelado", _ => "Sem SLA registrado"
    };
    public static string Format(DateTimeOffset instant, string zone) =>
        OfficeTimeZoneResolver.Format(instant, OfficeTimeZoneResolver.Resolve(zone));
    public static string Describe(FiscalSlaSnapshot snapshot) => snapshot.IsCancelled ? "Cancelado"
        : snapshot.ReleasedAt is { } released ? released <= snapshot.DueAt ? "Cumprido" : "Descumprido" : "Acompanhamento";
}
