using AccountingOffice.Application.Support;
using AccountingOffice.Api.Assistant;
using AccountingOffice.Api.Realtime;
using AccountingOffice.Application.Notifications;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.BusinessFiles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Assistant;

[Authorize(Policy = "OfficeMember")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class OfficeSummaryModel(
    OfficeAssistantSettings settings,
    IFiscalPortfolioQuery portfolio,
    GetOperationsDashboardHandler getDashboard,
    OfficeMessageReadService messageReads) : PageModel
{
    public const int ListLimit = 5;
    public IReadOnlyList<FiscalPortfolioRow> Overdue { get; private set; } = [];
    public IReadOnlyList<FiscalPortfolioRow> DueToday { get; private set; } = [];
    public IReadOnlyList<PendingServiceRequestSnapshot> Requests { get; private set; } = [];
    public IReadOnlyList<PendingBusinessFileSnapshot> FailedFiles { get; private set; } = [];
    public OfficeUnreadMessageSummary Messages { get; private set; } = new(0, []);

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        var actorId = CurrentUser.TeamMemberId(User);
        if (!(await settings.ReadAsync(actorId, ct)).Enabled)
            return RedirectToPage("/Assistant/Index");

        Overdue = (await portfolio.ReadAsync(actorId, null, FiscalPortfolioView.Overdue, ct))
            .Rows.Take(ListLimit).ToArray();
        DueToday = (await portfolio.ReadAsync(actorId, null, FiscalPortfolioView.Today, ct))
            .Rows.Take(ListLimit).ToArray();
        var operations = await getDashboard.HandleAsync(actorId, ct);
        Requests = operations.Requests.Take(ListLimit).ToArray();
        FailedFiles = operations.BusinessFiles.Where(file => file.Status == BusinessFileStatus.Failed)
            .Take(ListLimit).ToArray();
        Messages = await messageReads.GetSummaryAsync(User, ct);
        return Page();
    }
}
