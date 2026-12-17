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

    public ClientSnapshot Client { get; private set; } = null!;
    public JournalOverview Overview { get; private set; } = null!;
    public DateOnly Period { get; private set; }
    public JournalMovementSummary Movement { get; private set; } = null!;
    public string? AccountFilter { get; private set; }
    public IReadOnlyList<JournalEntry> DisplayedEntries { get; private set; } = [];
    public string Competencia => Period.ToString("yyyy-MM", CultureInfo.InvariantCulture);
    public string LastDate => Period.AddDays(DateTime.DaysInMonth(Period.Year, Period.Month) - 1)
        .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public bool CanRecord => !User.IsInRole(TeamRole.Viewer.ToString()) && Overview.Month is { ReviewedAt: null };
    private Guid ActorId => CurrentUser.TeamMemberId(User);

    public async Task OnGetAsync(Guid id, string? competencia, string? conta, CancellationToken ct)
    {
        await LoadAsync(id, AccountingMonthModel.ParsePeriod(competencia), conta, ct);
        Form.Id = Guid.NewGuid();
        Form.Date = Period.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    public async Task<IActionResult> OnGetExportAsync(Guid id, string? competencia, string? conta, CancellationToken ct)
    {
        await LoadAsync(id, AccountingMonthModel.ParsePeriod(competencia), conta, ct);
        if (Overview.Month is null)
            return NotFound();

        var csv = JournalCsv.Create(Client.LegalName, Overview, DisplayedEntries);
        return File(csv, "text/csv; charset=utf-8", $"lancamentos-{Client.Id:N}-{Competencia}.csv");
    }

    public async Task<IActionResult> OnPostAsync(Guid id, string? competencia, string? conta, CancellationToken ct)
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
            await LoadAsync(id, period, conta, ct);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostReverseAsync(Guid id, string? competencia, string? conta, CancellationToken ct)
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
            return RedirectToPage(new { id, competencia, conta });
        }
        catch (DomainException error) when (error is DomainValidationException or DomainConflictException)
        {
            ModelState.AddModelError(string.Empty, error.Message);
            await LoadAsync(id, period, conta, ct);
            Form.Id = Guid.NewGuid();
            Form.Date = Period.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return Page();
        }
    }

    public string? TakeNotice() => TempData[$"AccountingJournalNotice:{Client.Id}:{Competencia}"] as string;

    private async Task LoadAsync(Guid id, DateOnly period, string? conta, CancellationToken ct)
    {
        Period = period;
        Client = await getClient.HandleAsync(ActorId, id, ct);
        Overview = await months.ReadJournalAsync(ActorId, id, period, ct);
        Movement = JournalMovementSummary.From(Overview.Entries);
        AccountFilter = string.IsNullOrWhiteSpace(conta) ? null : conta.Trim();
        DisplayedEntries = AccountFilter is null
            ? Overview.Entries
            : Overview.Entries.Where(entry => entry.DebitCode == AccountFilter || entry.CreditCode == AccountFilter).ToArray();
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
