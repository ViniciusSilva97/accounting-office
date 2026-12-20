using System.Globalization;
using AccountingOffice.Application.Accounting;
using AccountingOffice.Application.Clients;
using AccountingOffice.Domain.Accounting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AccountingCashMovementModel(GetClientHandler getClient, IAccountingMonthService months) : PageModel
{
    public ClientSnapshot Client { get; private set; } = null!;
    public DateOnly Period { get; private set; }
    public bool HasMonth { get; private set; }
    public IReadOnlyList<LedgerAccount> Options { get; private set; } = [];
    public IReadOnlySet<string> SelectedCodes { get; private set; } = new HashSet<string>(StringComparer.Ordinal);
    public CashMovementOverview? Movement { get; private set; }
    public string Competencia => Period.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    public async Task OnGetAsync(Guid id, string? competencia, string[]? contas, CancellationToken ct)
    {
        Period = AccountingMonthModel.ParsePeriod(competencia);
        var actorId = CurrentUser.TeamMemberId(User);
        Client = await getClient.HandleAsync(actorId, id, ct);
        var journal = await months.ReadJournalAsync(actorId, Client.Id, Period, null, ct);
        HasMonth = journal.Month is not null;
        if (!HasMonth)
            return;

        Options = journal.Accounts.Where(account => account.Group == LedgerAccountGroup.Asset).ToArray();
        SelectedCodes = (contas ?? []).Where(code => !string.IsNullOrWhiteSpace(code))
            .Select(code => code.Trim()).ToHashSet(StringComparer.Ordinal);
        if (SelectedCodes.Count == 0)
            return;

        if (SelectedCodes.Any(code => !Options.Any(account => account.Code == code)))
        {
            ModelState.AddModelError(string.Empty, "Selecione apenas contas do ativo do cliente.");
            return;
        }

        var trialBalance = await months.ReadTrialBalanceAsync(actorId, Client.Id, Period, ct);
        Movement = CashMovementOverview.From(trialBalance, journal.Entries, SelectedCodes);
    }

    public async Task<IActionResult> OnGetExportAsync(Guid id, string? competencia, string[]? contas, CancellationToken ct)
    {
        await OnGetAsync(id, competencia, contas, ct);
        if (!HasMonth)
            return NotFound();
        if (Movement is null)
            return BadRequest("Selecione as contas do ativo do cliente para exportar.");

        var file = AccountingCashMovementCsv.Create(Client.LegalName, Competencia, SelectedCodes, Movement);
        return File(file, "text/csv; charset=utf-8", $"movimentacao-caixa-{Client.Id:N}-{Competencia}.csv");
    }

    public static string KindLabel(CashMovementKind kind) => kind switch
    {
        CashMovementKind.Inflow => "Entrada",
        CashMovementKind.Outflow => "Saída",
        CashMovementKind.Transfer => "Transferência interna",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
