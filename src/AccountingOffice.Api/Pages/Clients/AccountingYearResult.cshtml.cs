using AccountingOffice.Application.Accounting;
using AccountingOffice.Application.Clients;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AccountingYearResultModel(GetClientHandler getClient, IAccountingMonthService months) : PageModel
{
    public ClientSnapshot Client { get; private set; } = null!;
    public AccountingYearStatement Current { get; private set; } = null!;
    public AccountingYearStatement? Previous { get; private set; }

    public async Task<IActionResult> OnGetAsync(Guid id, int year, CancellationToken ct)
    {
        if (year is < 1 or > 9999)
            return NotFound();

        var actorId = CurrentUser.TeamMemberId(User);
        Client = await getClient.HandleAsync(actorId, id, ct);
        var timeline = await months.ReadFrameworksAsync(actorId, Client.Id, new DateOnly(year, 1, 1), ct);
        Current = await AccountingYearStatement.ReadAsync(months, actorId, Client.Id, year, timeline, ct);
        if (year > 1)
            Previous = await AccountingYearStatement.ReadAsync(months, actorId, Client.Id, year - 1, timeline, ct);
        return Page();
    }
}
