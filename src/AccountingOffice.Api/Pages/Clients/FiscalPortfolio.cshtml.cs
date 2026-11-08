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
    public bool ByDeadline { get; private set; }
    public FiscalPortfolioStatus? SelectedStatus { get; private set; }
    public IReadOnlyList<FiscalPortfolioRow> Rows { get; private set; } = [];
    public IReadOnlyList<FiscalPortfolioRow> VisibleRows { get; private set; } = [];
    public int TotalSteps { get; } = Enum.GetValues<FiscalRoutineStep>().Length;

    public async Task OnGetAsync(string? competencia, FiscalPortfolioStatus? status, bool porPrazo, CancellationToken ct)
    {
        if (!ModelState.IsValid || (status.HasValue && !Enum.IsDefined(status.Value)))
            throw new DomainValidationException("Selecione uma visualização e uma situação válidas.");

        DateOnly? period = null;
        if (!string.IsNullOrEmpty(competencia))
        {
            if (competencia.Length != 7 || !DateOnly.TryParseExact(competencia + "-01", "yyyy-MM-dd",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                throw new DomainValidationException("Informe o mês no formato ano e mês.");

            period = date;
        }

        var result = await portfolio.ReadAsync(CurrentUser.TeamMemberId(User), period, porPrazo, ct);
        Competencia = result.Period.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        ByDeadline = porPrazo;
        SelectedStatus = status;
        Rows = result.Rows;
        VisibleRows = status.HasValue ? Rows.Where(row => row.Status == status.Value).ToArray() : Rows;
    }

    public string Label(FiscalPortfolioStatus status) => status switch
    {
        FiscalPortfolioStatus.NotStarted => "Não iniciada",
        FiscalPortfolioStatus.InProgress => "Em andamento",
        FiscalPortfolioStatus.Overdue => "Em atraso",
        FiscalPortfolioStatus.Completed => "Concluída",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };
}
