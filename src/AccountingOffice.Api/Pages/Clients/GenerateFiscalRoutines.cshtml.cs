using System.Globalization;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class GenerateFiscalRoutinesModel(IFiscalRoutineService routines) : PageModel
{
    [BindProperty]
    public string Competencia { get; set; } = string.Empty;

    [BindProperty]
    public List<Guid> ClientIds { get; set; } = [];

    public IReadOnlyList<FiscalRoutineGenerationClient> Clients { get; private set; } = [];

    public async Task OnGetAsync(string? competencia, CancellationToken ct)
    {
        var preview = await routines.PreviewGenerationAsync(CurrentUser.TeamMemberId(User), ParsePeriod(competencia), ct);
        Competencia = preview.Period.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        Clients = preview.Clients;
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid)
            throw new DomainValidationException("Confira a competência e os clientes selecionados.");

        var period = ParsePeriod(Competencia)
            ?? throw new DomainValidationException("Selecione a competência.");
        var result = await routines.GenerateAsync(CurrentUser.TeamMemberId(User), period, ClientIds, ct);
        TempData["Notice"] = $"Rotinas criadas para {result.Created} cliente(s). Já existentes na seleção: {result.AlreadyStarted}.";
        return RedirectToPage("/Clients/FiscalPortfolio", new { competencia = Competencia });
    }

    private static DateOnly? ParsePeriod(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return null;
        if (value.Length != 7 || !DateOnly.TryParseExact(value + "-01", "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var period))
            throw new DomainValidationException("Informe o mês no formato ano e mês.");
        return period;
    }
}
