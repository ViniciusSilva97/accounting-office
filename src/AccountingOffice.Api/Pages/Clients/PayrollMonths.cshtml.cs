using System.Globalization;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Offices;
using AccountingOffice.Application.Payroll;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PayrollMonthsModel(
    GetClientHandler getClient,
    IClientPayrollMonthService payrollMonths,
    OfficeTimeZoneResolver timeZoneResolver) : PageModel
{
    public ClientSnapshot Client { get; private set; } = null!;
    public IReadOnlyList<PayrollMonthSnapshot> Months { get; private set; } = [];
    public TimeZoneInfo OfficeTimeZone { get; private set; } = TimeZoneInfo.Utc;
    public bool CanChange => !User.IsInRole(TeamRole.Viewer.ToString());

    public Task OnGetAsync(Guid id, CancellationToken cancellationToken) => LoadAsync(id, cancellationToken);

    public async Task<IActionResult> OnPostOpenAsync(Guid id, string? period, CancellationToken cancellationToken)
    {
        try
        {
            var month = ParsePeriod(period);
            var opened = await payrollMonths.OpenAsync(CurrentUser.TeamMemberId(User), id, month, cancellationToken);
            return ReturnToMonth(id, month, opened ? "Competência aberta." : "Essa competência já está aberta.");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostRecordProcessingAsync(
        Guid id, string? period, string? reference, CancellationToken cancellationToken)
    {
        try
        {
            var month = ParsePeriod(period);
            var recorded = await payrollMonths.RecordProcessingAsync(
                new RecordPayrollProcessingCommand(CurrentUser.TeamMemberId(User), id, month, reference), cancellationToken);
            return ReturnToMonth(id, month, recorded
                ? "Processamento externo registrado."
                : "O processamento já está registrado.");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostAddItemAsync(
        Guid id, string? period, string? title, CancellationToken cancellationToken)
    {
        try
        {
            var month = ParsePeriod(period);
            var added = await payrollMonths.AddItemAsync(
                new AddPayrollItemCommand(CurrentUser.TeamMemberId(User), id, month, title), cancellationToken);
            return ReturnToMonth(id, month, added ? "Pendência registrada." : "Essa pendência já foi registrada neste mês.");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostResolveItemAsync(
        Guid id, string? period, Guid itemId, CancellationToken cancellationToken)
    {
        try
        {
            var month = ParsePeriod(period);
            var resolved = await payrollMonths.ResolveItemAsync(
                new ResolvePayrollItemCommand(CurrentUser.TeamMemberId(User), id, month, itemId), cancellationToken);
            return ReturnToMonth(id, month, resolved ? "Pendência resolvida." : "Essa pendência já está resolvida.");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public static string PeriodKey(DateOnly period) => period.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    public string? TakeNotice(string key) => TempData[$"PayrollMonth:{key}"] as string;

    public string FormatDateTime(DateTimeOffset value) => OfficeTimeZoneResolver.Format(value, OfficeTimeZone);

    private IActionResult ReturnToMonth(Guid id, DateOnly month, string notice)
    {
        var key = PeriodKey(month);
        TempData[$"PayrollMonth:{key}"] = notice;
        return RedirectToPage(pageName: null, pageHandler: null, routeValues: new { id }, fragment: $"payroll-month-{key}");
    }

    private async Task LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        var actorId = CurrentUser.TeamMemberId(User);
        Client = await getClient.HandleAsync(actorId, id, cancellationToken);
        Months = await payrollMonths.ListAsync(actorId, id, cancellationToken);
        OfficeTimeZone = await timeZoneResolver.ResolveForClientAsync(id, cancellationToken);
    }

    private static DateOnly ParsePeriod(string? period) =>
        DateOnly.TryParseExact($"{period}-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month)
            ? month
            : throw new DomainValidationException("Informe o mês e o ano da competência.");
}
