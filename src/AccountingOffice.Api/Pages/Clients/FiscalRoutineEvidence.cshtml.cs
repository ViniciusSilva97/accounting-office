using System.Globalization;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Offices;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FiscalRoutineEvidenceModel(GetClientHandler getClient,
    IFiscalRoutineEvidenceService evidence, OfficeTimeZoneResolver timezone) : PageModel
{
    public ClientSnapshot Client { get; private set; } = null!;
    public FiscalRoutineEvidenceOverview Overview { get; private set; } = null!;
    public string Competencia { get; private set; } = string.Empty;
    public TimeZoneInfo TimeZone { get; private set; } = TimeZoneInfo.Utc;
    public bool CanChange => !User.IsInRole(TeamRole.Viewer.ToString());

    public async Task OnGetAsync(Guid id, string? competencia, CancellationToken ct)
    {
        var period = ParsePeriod(competencia);
        var actorId = CurrentUser.TeamMemberId(User);
        Client = await getClient.HandleAsync(actorId, id, ct);
        TimeZone = await timezone.ResolveForClientAsync(id, ct);
        Competencia = period.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        Overview = await evidence.GetAsync(actorId, id, period, ct);
    }

    public async Task<IActionResult> OnPostRecordAsync(Guid id, string? competencia,
        Guid evidenceId, Guid versionId, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new DomainValidationException("Confira a versão da evidência.");
        await evidence.RecordAsync(CurrentUser.TeamMemberId(User), id, ParsePeriod(competencia), evidenceId, versionId, ct);
        return RedirectToPage(new { id, competencia });
    }

    public async Task<IActionResult> OnPostWithdrawAsync(Guid id, string? competencia, Guid evidenceId, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new DomainValidationException("Confira a evidência selecionada.");
        await evidence.WithdrawAsync(CurrentUser.TeamMemberId(User), id, ParsePeriod(competencia), evidenceId, ct);
        return RedirectToPage(new { id, competencia });
    }

    public string LocalTime(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, TimeZone)
        .ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    private static DateOnly ParsePeriod(string? value)
    {
        if (value?.Length != 7 || !DateOnly.TryParseExact(value + "-01", "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var period))
            throw new DomainValidationException("Informe a competência no formato ano e mês.");
        return period;
    }
}

