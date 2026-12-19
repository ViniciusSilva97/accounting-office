using System.Globalization;
using AccountingOffice.Application.Accounting;
using AccountingOffice.Application.Clients;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AccountingTrialBalanceModel(GetClientHandler getClient, IAccountingMonthService months) : PageModel
{
    public ClientSnapshot Client { get; private set; } = null!;
    public DateOnly Period { get; private set; }
    public TrialBalanceOverview Report { get; private set; } = null!;
    public string Competencia => Period.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    public async Task OnGetAsync(Guid id, string? competencia, CancellationToken ct)
    {
        Period = AccountingMonthModel.ParsePeriod(competencia);
        var actorId = CurrentUser.TeamMemberId(User);
        Client = await getClient.HandleAsync(actorId, id, ct);
        Report = await months.ReadTrialBalanceAsync(actorId, Client.Id, Period, ct);
    }

    public async Task<IActionResult> OnGetExportAsync(Guid id, string? competencia, CancellationToken ct)
    {
        await OnGetAsync(id, competencia, ct);
        if (!Report.HasMonth)
            return NotFound();

        var csv = TrialBalanceCsv.Create(Client.LegalName, Competencia, Report);
        return File(csv, "text/csv; charset=utf-8", $"balancete-{Client.Id:N}-{Competencia}.csv");
    }
}
