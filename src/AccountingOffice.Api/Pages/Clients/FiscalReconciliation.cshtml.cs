using System.Globalization;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[RequestSizeLimit(600 * 1024)]
public sealed class FiscalReconciliationModel(GetClientHandler getClient) : PageModel
{
    public ClientSnapshot Client { get; private set; } = null!;
    public string Competencia { get; private set; } = string.Empty;
    public FiscalReconciliationResult? Result { get; private set; }

    public Task OnGetAsync(Guid id, string? competencia, CancellationToken ct) => LoadAsync(id, competencia, ct);

    public async Task<IActionResult> OnPostAsync(
        Guid id, string? competencia, IFormFile? officeFile, IFormFile? erpFile, CancellationToken ct)
    {
        var period = await LoadAsync(id, competencia, ct);
        if (!ModelState.IsValid)
            return Page();

        try
        {
            await using var office = OpenCsv(officeFile, "Escritório");
            await using var erp = OpenCsv(erpFile, "ERP");
            Result = await FiscalFileReconciliation.CompareAsync(office, erp, period, ct);
        }
        catch (DomainValidationException error)
        {
            ModelState.AddModelError(string.Empty, error.Message);
        }

        return Page();
    }

    private async Task<DateOnly> LoadAsync(Guid id, string? competencia, CancellationToken ct)
    {
        Client = await getClient.HandleAsync(CurrentUser.TeamMemberId(User), id, ct);
        Competencia = competencia ?? string.Empty;
        if (Competencia.Length == 7 && DateOnly.TryParseExact(Competencia + "-01", "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var period))
            return period;

        ModelState.AddModelError(string.Empty, "Informe a competência no formato ano e mês.");
        return default;
    }

    private static Stream OpenCsv(IFormFile? file, string source)
    {
        if (file is null || file.Length == 0 || file.Length > FiscalFileReconciliation.MaxFileBytes)
            throw new DomainValidationException($"{source}: selecione um arquivo CSV com até 256 KiB.");

        return file.OpenReadStream();
    }
}
