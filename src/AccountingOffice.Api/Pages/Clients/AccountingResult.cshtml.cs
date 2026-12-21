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

        if (Result.HasMonth)
        {
            var saved = await months.ReadClassificationAsync(actorId, Client.Id, Period, ct);
            Revision = saved.Revision;
            ShowSimulation = Revision > 0;
            foreach (var pair in saved.Categories)
                Categories[pair.Key] = pair.Value;
        }

        if (Result.HasMonth && Period > DateOnly.MinValue)
        {
            var previousPeriod = Period.AddMonths(-1);
            PreviousPeriod = previousPeriod;
            var previous = await months.ReadTrialBalanceAsync(actorId, Client.Id, previousPeriod, ct);
            if (previous.HasMonth)
            {
                PreviousResult = AccountingPeriodResult.From(previous);
                var prior = await months.ReadClassificationAsync(actorId, Client.Id, previousPeriod, ct);
                if (prior.Revision > 0)
                    PreviousClassification = prior;
            }
        }
    }

    public IReadOnlyList<PeriodResultAccount> StatementAccounts =>
        Result.Revenues.Concat(Result.CostsAndExpenses)
            .Concat(PreviousClassification is null ? PreviousResult?.Revenues ?? [] : [])
            .Concat(PreviousClassification is null ? PreviousResult?.CostsAndExpenses ?? [] : [])
            .DistinctBy(account => account.Code).OrderBy(account => account.Code, StringComparer.Ordinal).ToArray();

    public Dictionary<string, ResultCategory> Categories { get; } = new(StringComparer.Ordinal);
    public bool ShowSimulation { get; private set; }

    public ResultClassification? PreviousClassification { get; private set; }
    public int Revision { get; private set; }
    public string? Feedback { get; private set; }

    public async Task<IActionResult> OnPostSimulateAsync(Guid id, string? competencia, CancellationToken ct)
    {
        await OnGetAsync(id, competencia, ct);
        if (!Result.HasMonth)
            return NotFound();
        Categories.Clear();
        var form = await Request.ReadFormAsync(ct);
        foreach (var account in StatementAccounts)
        {
            var value = form["category-" + account.Code];
            if (value.Count == 1 && Enum.TryParse<ResultCategory>(value[0], out var category)
                && Enum.IsDefined(category) && category.ToString() == value[0])
                Categories[account.Code] = category;
        }

        ShowSimulation = true;
        if ((form.ContainsKey("revision") || form["operation"].ToString() == "save") && (!int.TryParse(form["revision"].ToString(), out var revision) || revision != Revision))
            return new ConflictObjectResult("A classificação mudou. Recarregue a página antes de salvar.");

        if (form["operation"].ToString() != "save")
        {
            Feedback = "Simulação temporária. Nenhuma alteração foi salva.";
            return Page();
        }

        var current = Result.Revenues.Concat(Result.CostsAndExpenses).Select(a => a.Code).ToHashSet();
        if (current.Count == 0 || !current.IsSubsetOf(Categories.Keys))
        {
            Feedback = "Classifique todas as contas do mês atual antes de salvar.";
            return Page();
        }

        var selection = Categories.Where(pair => current.Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        await months.SaveClassificationAsync(CurrentUser.TeamMemberId(User), Client.Id, Period, Revision, selection, ct);
        return RedirectToPage("/Clients/AccountingResult", null, new { id = Client.Id, competencia = Competencia }, "cpc51");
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
