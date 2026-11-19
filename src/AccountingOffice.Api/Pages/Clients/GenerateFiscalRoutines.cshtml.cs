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
    public FiscalRoutineModelPreview? ModelPreview { get; private set; }
    [BindProperty] public bool ConfirmModel { get; set; }
    [BindProperty] public Guid? TemplateRevisionId { get; set; }
    [BindProperty] public Guid? ChecklistRevisionId { get; set; }
    [BindProperty] public Guid? Modelo { get; set; }

    public async Task OnGetAsync(string? competencia, CancellationToken ct, Guid? modelo = null, string? filtroModelo = null)
    {
        if (!ModelState.IsValid)
            throw new DomainValidationException("Confira os dados do modelo e da competência.");
        var preview = await routines.PreviewGenerationAsync(CurrentUser.TeamMemberId(User), ParsePeriod(competencia), modelo, filtroModelo, ct);
        Competencia = preview.Period.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        Clients = preview.Clients;
        ModelPreview = preview.Model;
        Modelo = preview.Model?.Origin?.TemplateId;
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid || (!ConfirmModel && (TemplateRevisionId.HasValue || ChecklistRevisionId.HasValue || Modelo.HasValue)))
            throw new DomainValidationException("Confira a competência e os clientes selecionados.");

        var period = ParsePeriod(Competencia)
            ?? throw new DomainValidationException("Selecione a competência.");
        try
        {
            var actorId = CurrentUser.TeamMemberId(User);
            var result = ConfirmModel
                ? await routines.GenerateAsync(actorId, period, ClientIds, new(TemplateRevisionId, ChecklistRevisionId), ct)
                : await routines.GenerateAsync(actorId, period, ClientIds, ct);
            TempData["Notice"] = $"Rotinas criadas para {result.Created} cliente(s). Já existentes na seleção: {result.AlreadyStarted}.";
        }
        catch (DomainConflictException error)
        {
            TempData["Notice"] = error.Message;
            return RedirectToPage(new { competencia = Competencia, modelo = Modelo });
        }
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
