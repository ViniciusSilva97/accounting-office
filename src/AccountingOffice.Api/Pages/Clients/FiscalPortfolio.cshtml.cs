using System.Globalization;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Routines;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
public sealed class FiscalPortfolioModel(IFiscalPortfolioQuery portfolio) : PageModel
{
    public string Competencia { get; private set; } = string.Empty;
    public FiscalPortfolioView View { get; private set; }
    public bool ByDeadline => View != FiscalPortfolioView.Competence;
    public bool Upcoming => View == FiscalPortfolioView.Upcoming;
    public bool Overdue => View == FiscalPortfolioView.Overdue;
    public bool DueToday => View == FiscalPortfolioView.Today;
    public bool OpenOnly => Upcoming || Overdue || DueToday;
    public FiscalPortfolioStatus? SelectedStatus { get; private set; }
    public FiscalResponsibility Responsibility { get; private set; }
    public IReadOnlyList<FiscalPortfolioRow> Rows { get; private set; } = [];
    public IReadOnlyList<FiscalPortfolioRow> VisibleRows { get; private set; } = [];
    public int TotalSteps { get; } = Enum.GetValues<FiscalRoutineStep>().Length;

    public async Task OnGetAsync(string? competencia, FiscalPortfolioStatus? status, bool porPrazo,
        bool proximos, bool atrasados, bool hoje, FiscalResponsibility responsabilidade, CancellationToken ct)
    {
        if (!ModelState.IsValid || (status.HasValue && !Enum.IsDefined(status.Value))
            || !Enum.IsDefined(responsabilidade) || (proximos && atrasados) || (hoje && (proximos || atrasados)))
            throw new DomainValidationException("Selecione filtros válidos para consultar as rotinas.");

        DateOnly? period = null;
        if (!string.IsNullOrEmpty(competencia))
        {
            if (competencia.Length != 7 || !DateOnly.TryParseExact(competencia + "-01", "yyyy-MM-dd",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                throw new DomainValidationException("Informe o mês no formato ano e mês.");

            period = date;
        }

        var actorId = CurrentUser.TeamMemberId(User);
        var view = porPrazo ? FiscalPortfolioView.DeadlineMonth : FiscalPortfolioView.Competence;
        if (proximos)
            view = FiscalPortfolioView.Upcoming;
        if (atrasados)
            view = FiscalPortfolioView.Overdue;
        if (hoje)
            view = FiscalPortfolioView.Today;
        var result = await portfolio.ReadAsync(actorId, period, view, ct);
        Competencia = result.Period.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        View = view;
        SelectedStatus = OpenOnly ? null : status;
        Responsibility = responsabilidade;
        Rows = FiscalPortfolioFilters.ByResponsibility(result.Rows, responsabilidade, actorId);
        VisibleRows = SelectedStatus is { } selected ? Rows.Where(row => row.Status == selected).ToArray() : Rows;
    }

    public string StatusTone(FiscalPortfolioStatus status) => status switch
    {
        FiscalPortfolioStatus.Overdue => "fiscal-overdue",
        FiscalPortfolioStatus.InProgress => "onboarding",
        FiscalPortfolioStatus.Completed => "active",
        _ => string.Empty,
    };

    public string Label(FiscalPortfolioStatus status) => status switch
    {
        FiscalPortfolioStatus.NotStarted => "Não iniciada",
        FiscalPortfolioStatus.InProgress => "Em andamento",
        FiscalPortfolioStatus.Overdue => "Em atraso",
        FiscalPortfolioStatus.Completed => "Concluída",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };
}
