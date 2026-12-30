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

    public FrameworkTimeline Frameworks { get; private set; } = new([]);
    public FrameworkChange? CurrentFramework => Frameworks.At(Period);
    public static string FrameworkLabel(ReportingFramework model) => model switch
    {
        ReportingFramework.Tg1002 => "NBC TG 1002 · Microentidades",
        ReportingFramework.Tg1001 => "NBC TG 1001 · Pequenas empresas",
        ReportingFramework.Tg1000 => "NBC TG 1000 · Pequenas e médias empresas",
        ReportingFramework.Full => "Normas completas",
        _ => throw new ArgumentOutOfRangeException(nameof(model))
    };

    public async Task<IActionResult> OnPostFrameworkAsync(Guid id, string competencia, CancellationToken ct)
    {
        if (!DateOnly.TryParseExact(competencia + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var period))
            return BadRequest();

        var form = await Request.ReadFormAsync(ct);
        var name = form["framework"].ToString();
        if (!Enum.TryParse<ReportingFramework>(name, out var framework) || !Enum.IsDefined(framework)
            || framework.ToString() != name || !int.TryParse(form["frameworkRevision"].ToString(), out var revision))
            return BadRequest("Confira o modelo contábil e a versão da página.");

        await months.SaveFrameworkAsync(CurrentUser.TeamMemberId(User), id, period, revision, framework, ct);
        return RedirectToPage("/Clients/AccountingResult", null, new { id, competencia }, "modelo");
    }

    public ReportingFramework? StatementModel => CurrentFramework?.Model;
    public MicroMapping? Micro { get; private set; }
    public MicroStatement? PreviousMicro { get; private set; }
    public int? PreviousMicroRevision { get; private set; }
    public string? MicroFeedback { get; private set; }

    public async Task<IActionResult> OnPostMicroAsync(Guid id, string competencia, CancellationToken ct)
    {
        await OnGetAsync(id, competencia, ct);
        if (Micro is null || competencia != Competencia || StatementModel is not { } framework)
            return BadRequest("Confira o modelo e a competência.");

        var form = await Request.ReadFormAsync(ct);
        if (form["statementModel"].ToString() != framework.ToString())
            return new ConflictObjectResult("O modelo mudou. Recarregue a competência.");
        if (!int.TryParse(form["microRevision"].ToString(), out var revision) || revision != Micro.Revision)
            return new ConflictObjectResult("As rubricas mudaram. Recarregue a página.");

        var lines = new Dictionary<string, MicroLine>();
        foreach (var account in Result.Revenues.Concat(Result.CostsAndExpenses))
        {
            var value = form["micro-" + account.Code].ToString();
            if (Enum.TryParse<MicroLine>(value, out var line) && MicroStatement.Supports(framework, line) && line.ToString() == value)
                lines.Add(account.Code, line);
        }

        Micro = new(revision, lines);
        if (lines.Count == 0 || lines.Count != Result.Revenues.Count + Result.CostsAndExpenses.Count)
        {
            MicroFeedback = "Selecione uma rubrica para cada conta. As alterações não foram salvas.";
            return Page();
        }

        await months.SaveMicroMappingAsync(CurrentUser.TeamMemberId(User), id, Period, revision, lines, framework, ct);
        return RedirectToPage("/Clients/AccountingResult", null, new { id, competencia }, "micro");
    }

    public async Task OnGetAsync(Guid id, string? competencia, CancellationToken ct)
    {
        Period = AccountingMonthModel.ParsePeriod(competencia);
        var actorId = CurrentUser.TeamMemberId(User);
        Client = await getClient.HandleAsync(actorId, id, ct);
        Result = AccountingPeriodResult.From(await months.ReadTrialBalanceAsync(actorId, Client.Id, Period, ct));

        if (Result.HasMonth)
        {
            Frameworks = await months.ReadFrameworksAsync(actorId, Client.Id, Period, ct);
            if (StatementModel is ReportingFramework.Tg1002 or ReportingFramework.Tg1001 or ReportingFramework.Tg1000)
                Micro = await months.ReadMicroMappingAsync(actorId, Client.Id, Period, StatementModel.Value, ct);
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
                if (Micro != null && StatementModel is { } model && Frameworks.At(previousPeriod)?.Model == model)
                {
                    var mapping = await months.ReadMicroMappingAsync(actorId, Client.Id, previousPeriod, model, ct);
                    if (mapping.Revision > 0 && PreviousResult.Revenues.Count + PreviousResult.CostsAndExpenses.Count > 0)
                    {
                        PreviousMicro = MicroStatement.From(PreviousResult, mapping.Lines, model);
                        PreviousMicroRevision = mapping.Revision;
                    }
                }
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

    public bool CanPrint => StatementModel == ReportingFramework.Full && Revision > 0 &&
        Feedback is null && (Result.Revenues.Count > 0 || Result.CostsAndExpenses.Count > 0);

    public bool CanPrintSimplified => Micro is { Revision: > 0 } && MicroFeedback is null &&
        StatementModel is ReportingFramework.Tg1000 or ReportingFramework.Tg1001 or ReportingFramework.Tg1002 &&
        (Result.Revenues.Count + Result.CostsAndExpenses.Count > 0) &&
        MicroStatement.From(Result, Micro.Lines, StatementModel.Value).Pending.Count == 0;

    public async Task<IActionResult> OnGetPrintSimplifiedAsync(Guid id, string competencia, string? framework,
        int revision, CancellationToken ct)
    {
        await OnGetAsync(id, competencia, ct);
        if (!Result.HasMonth || competencia != Competencia)
            return NotFound();
        if (!CanPrintSimplified || framework != StatementModel?.ToString() || revision != Micro!.Revision)
            return new ConflictObjectResult("Confira o modelo, recarregue o resultado e salve todas as rubricas.");

        return Partial("_SimplifiedStatementPrint", this);
    }

    public async Task<IActionResult> OnGetPrintAsync(Guid id, string competencia, int revision, CancellationToken ct)
    {
        await OnGetAsync(id, competencia, ct);
        if (!Result.HasMonth || competencia != Competencia)
            return NotFound();
        if (!CanPrint || revision != Revision || ClassifiedResult.From(Result, Categories).Pending != 0)
            return new ConflictObjectResult("Confira o modelo, recarregue o resultado e salve a classificação completa.");

        return Partial("_Cpc51Print", this);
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
