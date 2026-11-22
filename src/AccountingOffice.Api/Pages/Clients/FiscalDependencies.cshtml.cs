using System.Globalization;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FiscalDependenciesModel(IFiscalRoutineDependencyService service) : PageModel
{
    public FiscalDependencies State { get; private set; } = null!;
    public string Competencia { get; private set; } = "";
    public Guid NewLinkId { get; } = Guid.NewGuid();

    public async Task OnGetAsync(Guid id, string? competencia, CancellationToken ct, int pagina = 1)
    {
        if (!ModelState.IsValid) throw new DomainValidationException("Confira os filtros.");
        var period = Parse(competencia); Competencia = period.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        State = await service.ReadDependenciesAsync(CurrentUser.TeamMemberId(User), id, period, pagina, ct);
    }

    public async Task<IActionResult> OnPostAddAsync(Guid id, string? competencia, Guid linkId,
        string? anterior, string? reason, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new DomainValidationException("Confira os dados da dependência.");
        await service.AddDependencyAsync(CurrentUser.TeamMemberId(User), id, Parse(competencia), linkId, Parse(anterior), reason ?? "", ct);
        return RedirectToPage(new { id, competencia });
    }

    public async Task<IActionResult> OnPostCancelAsync(Guid id, string? competencia, Guid linkId, string? reason, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new DomainValidationException("Confira os dados do cancelamento.");
        await service.CancelDependencyAsync(CurrentUser.TeamMemberId(User), id, Parse(competencia), linkId, reason ?? "", ct);
        return RedirectToPage(new { id, competencia });
    }

    private static DateOnly Parse(string? value) => value?.Length == 7
        && DateOnly.TryParseExact(value + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var period)
            ? period : throw new DomainValidationException("Informe a competência no formato ano e mês.");
}
