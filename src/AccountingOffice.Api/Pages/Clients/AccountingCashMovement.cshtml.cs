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
    public const int BalanceInputLength = 24;
    public string? BalanceInput { get; private set; }
    public string? BalanceError { get; private set; }
    public CashBalanceComparison? Comparison { get; private set; }
    public string? StartFilter { get; private set; }
    public string? EndFilter { get; private set; }
    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }
    private DateOnly LastDay => new(Period.Year, Period.Month, DateTime.DaysInMonth(Period.Year, Period.Month));
    public string FirstDate => FormatDate(Period);
    public string LastDate => FormatDate(LastDay);
    public string Competencia => Period.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    public async Task OnGetAsync(Guid id, string? competencia, string[]? contas, string? inicio, string? fim,
        CancellationToken ct)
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
        StartFilter = string.IsNullOrWhiteSpace(inicio) ? null : inicio.Trim();
        EndFilter = string.IsNullOrWhiteSpace(fim) ? null : fim.Trim();
        if (!AccountingJournalModel.TryFilterDate(StartFilter, Period, out var start)
            || !AccountingJournalModel.TryFilterDate(EndFilter, Period, out var end))
        {
            ModelState.AddModelError(string.Empty, "Informe datas válidas dentro da competência selecionada.");
            return;
        }

        StartDate = start ?? Period;
        EndDate = end ?? LastDay;
        if (StartDate > EndDate)
        {
            ModelState.AddModelError(string.Empty, "A data inicial deve ser anterior ou igual à data final.");
            return;
        }

        if (SelectedCodes.Count == 0)
            return;

        if (SelectedCodes.Any(code => !Options.Any(account => account.Code == code)))
        {
            ModelState.AddModelError(string.Empty, "Selecione apenas contas do ativo do cliente.");
            return;
        }

        var trialBalance = await months.ReadTrialBalanceAsync(actorId, Client.Id, Period, ct);
        Movement = CashMovementOverview.From(trialBalance, journal.Entries, SelectedCodes, StartDate, EndDate);
    }

    public async Task<IActionResult> OnGetExportAsync(Guid id, string? competencia, string[]? contas, string? inicio, string? fim,
        CancellationToken ct)
    {
        await OnGetAsync(id, competencia, contas, inicio, fim, ct);
        if (!HasMonth)
            return NotFound();
        if (Movement is null)
            return ModelState.IsValid ? BadRequest("Selecione as contas do ativo do cliente para exportar.")
                : BadRequest(ModelState);

        return Export(Movement);
    }

    public async Task<IActionResult> OnPostCompareAsync(Guid id, string? competencia, string[]? contas, string? inicio,
        string? fim, string? saldoInformado, string? acao, CancellationToken ct)
    {
        await OnGetAsync(id, competencia, contas, inicio, fim, ct);
        if (!HasMonth)
            return NotFound();
        if (Movement is not { } movement)
            return BadRequest("Confira a seleção de contas e as datas do período.");

        BalanceInput = saldoInformado?.Trim();
        var export = acao == "exportar";
        var culture = AccountingJournalModel.BrazilianCulture;
        const NumberStyles styles = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;
        if (BalanceInput is not { Length: > 0 and <= BalanceInputLength } input
            || HasMoreThanTwoDecimalPlaces(input)
            || !decimal.TryParse(input, styles, culture, out var balance))
        {
            BalanceError = "Informe um saldo em reais com até duas casas decimais, como 1250,50 ou -25,00.";
            return export ? BadRequest(BalanceError) : Page();
        }

        Comparison = movement.CompareBalance(balance);
        return export ? Export(movement) : Page();
    }

    private FileContentResult Export(CashMovementOverview movement)
    {
        var file = AccountingCashMovementCsv.Create(Client.LegalName, Competencia, SelectedCodes, StartDate, EndDate,
            movement, Comparison);
        var reportName = Comparison is null ? "movimentacao-caixa" : "conferencia-caixa";
        return File(file, "text/csv; charset=utf-8", $"{reportName}-{Client.Id:N}-{Competencia}.csv");
    }

    private static bool HasMoreThanTwoDecimalPlaces(string input)
    {
        var separator = input.IndexOf(',');
        return separator >= 0 && input.Length - separator - 1 > 2;
    }

    private static string FormatDate(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string KindLabel(CashMovementKind kind) => kind switch
    {
        CashMovementKind.Inflow => "Entrada",
        CashMovementKind.Outflow => "Saída",
        CashMovementKind.Transfer => "Transferência interna",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
