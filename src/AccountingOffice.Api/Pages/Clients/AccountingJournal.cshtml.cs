using System.Globalization;
using AccountingOffice.Application.Accounting;
using AccountingOffice.Application.Clients;
using AccountingOffice.Domain.Accounting;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AccountingJournalModel(GetClientHandler getClient, IAccountingMonthService months) : PageModel
{
    public static readonly CultureInfo BrazilianCulture = CultureInfo.GetCultureInfo("pt-BR");

    [BindProperty]
    public EntryForm Form { get; set; } = new();

    [BindProperty]
    public ReversalForm Reversal { get; set; } = new();

    [BindProperty(SupportsGet = true)]
    public string? Busca { get; set; }

    public string? HistoryFilter => string.IsNullOrWhiteSpace(Busca) ? null : Busca.Trim();

    public ClientSnapshot Client { get; private set; } = null!;
    public JournalOverview Overview { get; private set; } = null!;
    public DateOnly Period { get; private set; }
    public JournalMovementSummary Movement { get; private set; } = null!;
    public string? AccountFilter { get; private set; }
    public string? StartFilter { get; private set; }
    public string? EndFilter { get; private set; }
    public string? DateFilterError { get; private set; }
    public IReadOnlyList<JournalEntry> DisplayedEntries { get; private set; } = [];
    public string Competencia => Period.ToString("yyyy-MM", CultureInfo.InvariantCulture);
    public string FirstDate => $"{Competencia}-01";
    public string LastDate => Period.AddDays(DateTime.DaysInMonth(Period.Year, Period.Month) - 1)
        .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public bool CanRecord => !User.IsInRole(TeamRole.Viewer.ToString()) && Overview.Month is { ReviewedAt: null };
    private Guid ActorId => CurrentUser.TeamMemberId(User);

    public async Task OnGetAsync(Guid id, string? competencia, string? conta, string? inicio, string? fim, CancellationToken ct)
    {
        await LoadAsync(id, AccountingMonthModel.ParsePeriod(competencia), conta, inicio, fim, ct);
        Form.Id = Guid.NewGuid();
        Form.Date = Period.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    public async Task<IActionResult> OnGetExportAsync(Guid id, string? competencia, string? conta, string? inicio, string? fim, CancellationToken ct)
    {
        await LoadAsync(id, AccountingMonthModel.ParsePeriod(competencia), conta, inicio, fim, ct);
        if (Overview.Month is null)
            return NotFound();

        if (DateFilterError is { } error)
            return BadRequest(error);

        var csv = JournalCsv.Create(Client.LegalName, Overview, DisplayedEntries);
        return File(csv, "text/csv; charset=utf-8", $"lancamentos-{Client.Id:N}-{Competencia}.csv");
    }

    public async Task<IActionResult> OnPostAsync(Guid id, string? competencia, string? conta, string? inicio, string? fim, CancellationToken ct)
    {
        var period = AccountingMonthModel.ParsePeriod(competencia);
        try
        {
            if (!ModelState.IsValid || !DateOnly.TryParseExact(Form.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var date))
                throw new DomainValidationException("Confira a data e os dados do lançamento.");

            if (!decimal.TryParse(Form.Amount?.Trim(), NumberStyles.AllowDecimalPoint, BrazilianCulture, out var amount))
                throw new DomainValidationException("Informe o valor em reais, por exemplo 150,50.");

            await months.RecordJournalEntryAsync(ActorId, id, period,
                new JournalEntryDraft(Form.Id, date, Form.Description, Form.Debit, Form.Credit, amount, Form.EvidenceId), ct);
            TempData[$"AccountingJournalNotice:{id}:{competencia}"] = "Lançamento registrado.";
            return RedirectToPage(new { id, competencia });
        }
        catch (DomainException error) when (error is DomainValidationException or DomainConflictException)
        {
            ModelState.AddModelError(string.Empty, error.Message);
            await LoadAsync(id, period, conta, inicio, fim, ct);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostReverseAsync(Guid id, string? competencia, string? conta, string? inicio, string? fim, CancellationToken ct)
    {
        var period = AccountingMonthModel.ParsePeriod(competencia);
        try
        {
            if (!ModelState.IsValid || Reversal.OriginalId == Guid.Empty
                || !DateOnly.TryParseExact(Reversal.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var date))
                throw new DomainValidationException("Confira a data e os dados do estorno.");

            await months.ReverseJournalEntryAsync(ActorId, id, period, Reversal.OriginalId, date, Reversal.Reason, ct);
            TempData[$"AccountingJournalNotice:{id}:{competencia}"] = "Estorno registrado.";
            return RedirectToPage(new { id, competencia, conta, inicio, fim, busca = HistoryFilter });
        }
        catch (DomainException error) when (error is DomainValidationException or DomainConflictException)
        {
            ModelState.AddModelError(string.Empty, error.Message);
            await LoadAsync(id, period, conta, inicio, fim, ct);
            Form.Id = Guid.NewGuid();
            Form.Date = Period.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return Page();
        }
    }

    public string? TakeNotice() => TempData[$"AccountingJournalNotice:{Client.Id}:{Competencia}"] as string;

    private async Task LoadAsync(Guid id, DateOnly period, string? conta, string? inicio, string? fim, CancellationToken ct)
    {
        Period = period;
        Client = await getClient.HandleAsync(ActorId, id, ct);
        AccountFilter = string.IsNullOrWhiteSpace(conta) ? null : conta.Trim();
        Overview = await months.ReadJournalAsync(ActorId, id, period, AccountFilter, ct);
        Movement = JournalMovementSummary.From(Overview.Entries);
        StartFilter = string.IsNullOrWhiteSpace(inicio) ? null : inicio.Trim();
        EndFilter = string.IsNullOrWhiteSpace(fim) ? null : fim.Trim();
        if (!TryFilterDate(StartFilter, period, out var startDate) || !TryFilterDate(EndFilter, period, out var endDate))
        {
            DateFilterError = "Informe datas válidas dentro da competência selecionada.";
            return;
        }
        if (startDate > endDate)
        {
            DateFilterError = "A data inicial deve ser igual ou anterior à data final.";
            return;
        }

        var history = HistoryFilter;
        DisplayedEntries = Overview.Entries.Where(entry =>
            (AccountFilter is null || entry.DebitCode == AccountFilter || entry.CreditCode == AccountFilter)
            && (startDate is null || entry.EntryDate >= startDate.Value)
            && (endDate is null || entry.EntryDate <= endDate.Value)
            && (history is null || BrazilianCulture.CompareInfo.IndexOf(entry.Description, history,
                CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0)).ToArray();
    }

    public static string FormatAccountBalance(decimal netDebit)
    {
        var amount = Math.Abs(netDebit).ToString("C", BrazilianCulture);
        return netDebit switch
        {
            > 0 => $"{amount} devedor",
            < 0 => $"{amount} credor",
            _ => amount,
        };
    }

    internal static bool TryFilterDate(string? value, DateOnly period, out DateOnly? result)
    {
        result = null;
        if (value is null)
            return true;
        if (!DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            || date.Year != period.Year || date.Month != period.Month)
            return false;

        result = date;
        return true;
    }

    public sealed class ReversalForm
    {
        public Guid OriginalId { get; set; }
        public string? Date { get; set; }
        public string? Reason { get; set; }
    }

    public sealed class EntryForm
    {
        public Guid Id { get; set; }
        public string? Date { get; set; }
        public string? Description { get; set; }
        public string? Debit { get; set; }
        public string? Credit { get; set; }
        public string? Amount { get; set; }
        public Guid? EvidenceId { get; set; }
    }
}
