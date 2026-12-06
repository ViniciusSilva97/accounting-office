using System.Globalization;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Documents;
using AccountingOffice.Application.Offices;
using AccountingOffice.Application.Payroll;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Payroll;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PayrollMonthsModel(
    GetClientHandler getClient,
    IClientPayrollMonthService payrollMonths,
    ListClientDocumentsHandler listDocuments,
    OfficeTimeZoneResolver timeZoneResolver) : PageModel
{
    public ClientSnapshot Client { get; private set; } = null!;
    public IReadOnlyList<PayrollMonthSnapshot> Months { get; private set; } = [];
    public IReadOnlyList<ClientDocumentSnapshot> EligibleDocuments { get; private set; } = [];
    public TimeZoneInfo OfficeTimeZone { get; private set; } = TimeZoneInfo.Utc;
    public bool CanChange => !User.IsInRole(TeamRole.Viewer.ToString());

    public Task OnGetAsync(Guid id, CancellationToken cancellationToken) => LoadAsync(id, cancellationToken);

    public async Task<IActionResult> OnPostOpenAsync(Guid id, string? period, CancellationToken cancellationToken)
    {
        try
        {
            var month = ParsePeriod(period);
            var opened = await payrollMonths.OpenAsync(CurrentUser.TeamMemberId(User), id, month, cancellationToken);
            return ReturnToMonth(id, month, opened ? "Competência aberta." : "Essa competência já existe.");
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

    public async Task<IActionResult> OnPostLinkDocumentAsync(
        Guid id, string? period, Guid versionId, PayrollMonthDocumentKind? kind, CancellationToken cancellationToken)
    {
        try
        {
            var month = ParsePeriod(period);
            if (!ModelState.IsValid || kind is null || versionId == Guid.Empty)
            {
                throw new DomainValidationException("Selecione o tipo e a versão do documento.");
            }

            var linked = await payrollMonths.LinkDocumentAsync(
                new LinkPayrollMonthDocumentCommand(CurrentUser.TeamMemberId(User), id, month, versionId, kind.Value),
                cancellationToken);
            return ReturnToMonth(id, month, linked ? "Documento vinculado." : "Essa versão já está vinculada.");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostUnlinkDocumentAsync(
        Guid id, string? period, Guid linkId, CancellationToken cancellationToken)
    {
        try
        {
            var month = ParsePeriod(period);
            var removed = await payrollMonths.UnlinkDocumentAsync(
                new UnlinkPayrollMonthDocumentCommand(CurrentUser.TeamMemberId(User), id, month, linkId),
                cancellationToken);
            return ReturnToMonth(id, month, removed ? "Documento desvinculado." : "Esse vínculo já está encerrado.");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostCloseAsync(Guid id, string? period, CancellationToken cancellationToken)
    {
        try
        {
            var month = ParsePeriod(period);
            var closed = await payrollMonths.CloseAsync(CurrentUser.TeamMemberId(User), id, month, cancellationToken);
            return ReturnToMonth(id, month, closed ? "Competência fechada." : "Essa competência já está fechada.");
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
        if (CanChange && Months.Any(month => month.ClosedAt is null))
        {
            EligibleDocuments = (await listDocuments.HandleAsync(actorId, id, cancellationToken))
                .Where(document => document.Category == ClientDocumentCategory.Payroll && document.Competence.HasValue)
                .ToArray();
        }
        OfficeTimeZone = await timeZoneResolver.ResolveForClientAsync(id, cancellationToken);
    }

    private static DateOnly ParsePeriod(string? period) =>
        DateOnly.TryParseExact($"{period}-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month)
            ? month
            : throw new DomainValidationException("Informe o mês e o ano da competência.");
}
