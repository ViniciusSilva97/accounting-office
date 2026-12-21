using System.Globalization;
using AccountingOffice.Application.Accounting;
using AccountingOffice.Application.Clients;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AccountingResultModel(GetClientHandler getClient, IAccountingMonthService months) : PageModel
{
    public ClientSnapshot Client { get; private set; } = null!;
    public DateOnly Period { get; private set; }
    public AccountingPeriodResult Result { get; private set; } = null!;
    public DateOnly? PreviousPeriod { get; private set; }
    public AccountingPeriodResult? PreviousResult { get; private set; }
    public string? PreviousCompetencia => PreviousPeriod?.ToString("yyyy-MM", CultureInfo.InvariantCulture);
    public string Competencia => Period.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    public async Task OnGetAsync(Guid id, string? competencia, CancellationToken ct)
    {
        Period = AccountingMonthModel.ParsePeriod(competencia);
        var actorId = CurrentUser.TeamMemberId(User);
        Client = await getClient.HandleAsync(actorId, id, ct);
        Result = AccountingPeriodResult.From(await months.ReadTrialBalanceAsync(actorId, Client.Id, Period, ct));

        if (Result.HasMonth && Period > DateOnly.MinValue)
        {
            var previousPeriod = Period.AddMonths(-1);
            PreviousPeriod = previousPeriod;
            var previous = await months.ReadTrialBalanceAsync(actorId, Client.Id, previousPeriod, ct);
            if (previous.HasMonth)
                PreviousResult = AccountingPeriodResult.From(previous);
        }
    }

    public async Task<IActionResult> OnGetExportAsync(Guid id, string? competencia, CancellationToken ct)
    {
        await OnGetAsync(id, competencia, ct);
        if (!Result.HasMonth)
            return NotFound();

        var csv = AccountingResultCsv.Create(Client.LegalName, Competencia, PreviousCompetencia, Result, PreviousResult);
        return File(csv, "text/csv; charset=utf-8", $"resultado-{Client.Id:N}-{Competencia}.csv");
    }
}
