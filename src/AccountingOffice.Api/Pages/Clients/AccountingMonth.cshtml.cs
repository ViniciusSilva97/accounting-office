using System.Globalization;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Accounting;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Offices;
using AccountingOffice.Domain.Accounting;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AccountingMonthModel(GetClientHandler getClient, IAccountingMonthService months,
    OfficeTimeZoneResolver timeZoneResolver, IApplicationClock clock) : PageModel
{
    public ClientSnapshot Client { get; private set; } = null!;
    public AccountingMonthOverview Overview { get; private set; } = null!;
    public string Competencia { get; private set; } = string.Empty;
    public TimeZoneInfo OfficeTimeZone { get; private set; } = TimeZoneInfo.Utc;
    public bool CanChange => !User.IsInRole(TeamRole.Viewer.ToString());
    private Guid ActorId => CurrentUser.TeamMemberId(User);

    public async Task OnGetAsync(Guid id, string? competencia, CancellationToken ct)
    {
        Client = await getClient.HandleAsync(ActorId, id, ct);
        OfficeTimeZone = await timeZoneResolver.ResolveForClientAsync(id, ct);
        var localDate = TimeZoneInfo.ConvertTime(clock.UtcNow, OfficeTimeZone);
        await LoadOverviewAsync(id, competencia ?? localDate.ToString("yyyy-MM", CultureInfo.InvariantCulture), ct);
    }

    public Task<IActionResult> OnPostOpenAsync(Guid id, string? competencia, CancellationToken ct) =>
        WriteAsync(id, competencia, period => months.OpenAsync(ActorId, id, period, ct), ct);

    public Task<IActionResult> OnPostChecklistAsync(
        Guid id, string? competencia, AccountingChecklist? item, bool? completed, CancellationToken ct) =>
        WriteAsync(id, competencia, period => item is { } check && completed is { } value
            ? months.SetChecklistItemAsync(ActorId, id, period, check, value, ct)
            : throw new DomainValidationException("Confira o item do checklist."), ct);

    public Task<IActionResult> OnPostAddItemAsync(Guid id, string? competencia, string? title, CancellationToken ct) =>
        WriteAsync(id, competencia, period => months.AddItemAsync(ActorId, id, period, title, ct), ct);

    public Task<IActionResult> OnPostResolveItemAsync(Guid id, string? competencia, Guid itemId, CancellationToken ct) =>
        WriteAsync(id, competencia, period => months.ResolveItemAsync(ActorId, id, period, itemId, ct), ct);

    public Task<IActionResult> OnPostReviewAsync(Guid id, string? competencia, CancellationToken ct) =>
        WriteAsync(id, competencia, period => months.ReviewAsync(ActorId, id, period, ct), ct);

    public Guid NewEvidenceId { get; } = Guid.NewGuid();

    public Task<IActionResult> OnPostLinkEvidenceAsync(
        Guid id, string? competencia, Guid evidenceId, Guid versionId, CancellationToken ct) =>
        WriteAsync(id, competencia, period => months.LinkEvidenceAsync(ActorId, id, period, evidenceId, versionId, ct), ct);

    public Task<IActionResult> OnPostRemoveEvidenceAsync(Guid id, string? competencia, Guid evidenceId, CancellationToken ct) =>
        WriteAsync(id, competencia, period => months.RemoveEvidenceAsync(ActorId, id, period, evidenceId, ct), ct);

    public string LocalTime(DateTimeOffset instant) => OfficeTimeZoneResolver.Format(instant, OfficeTimeZone);

    private async Task<IActionResult> WriteAsync(Guid id, string? competencia, Func<DateOnly, Task> apply, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            throw new DomainValidationException("Confira os dados da competência contábil.");

        var period = ParsePeriod(competencia);
        try
        {
            await apply(period);
            return RedirectToPage(new { id, competencia });
        }
        catch (DomainException error) when (error is DomainValidationException or DomainConflictException)
        {
            ModelState.AddModelError(string.Empty, error.Message);
            await OnGetAsync(id, competencia, ct);
            return Page();
        }
    }

    private async Task LoadOverviewAsync(Guid id, string competencia, CancellationToken ct)
    {
        var period = ParsePeriod(competencia);
        Competencia = period.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        Overview = await months.ReadAsync(ActorId, id, period, ct);
    }

    internal static DateOnly ParsePeriod(string? value)
    {
        if (value?.Length != 7 || !DateOnly.TryParseExact(value + "-01", "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var period))
            throw new DomainValidationException("Informe a competência no formato ano e mês.");
        return period;
    }
}
