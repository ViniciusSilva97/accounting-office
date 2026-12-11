using AccountingOffice.Application.Offices;
using AccountingOffice.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Team;

[Authorize(Policy = "OfficeMember")]
[Authorize(Roles = nameof(TeamRole.Admin))]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PortalRequestsModel(IOfficePortalRequestSettings settings) : PageModel
{
    [BindProperty]
    public bool? OpeningEnabled { get; set; }

    [BindProperty]
    public bool? FileUploadEnabled { get; set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        var snapshot = await settings.ReadAsync(CurrentUser.TeamMemberId(User), cancellationToken);
        OpeningEnabled = snapshot.RequestOpeningEnabled;
        FileUploadEnabled = snapshot.FileUploadEnabled;
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || OpeningEnabled is not { } enabled)
        {
            ModelState.AddModelError(nameof(OpeningEnabled), "Escolha uma opção para novas solicitações.");
            FileUploadEnabled = (await settings.ReadAsync(CurrentUser.TeamMemberId(User), cancellationToken)).FileUploadEnabled;
            return Page();
        }

        await settings.SetOpeningAsync(CurrentUser.TeamMemberId(User), enabled, cancellationToken);
        TempData["Notice"] = "Configuração de solicitações salva.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostFileUploadAsync(CancellationToken cancellationToken)
    {
        var actorId = CurrentUser.TeamMemberId(User);
        if (!ModelState.IsValid || FileUploadEnabled is not { } enabled)
        {
            ModelState.AddModelError(nameof(FileUploadEnabled), "Escolha uma opção para o envio de arquivos.");
            OpeningEnabled = (await settings.ReadAsync(actorId, cancellationToken)).RequestOpeningEnabled;
            return Page();
        }

        await settings.SetFileUploadAsync(actorId, enabled, cancellationToken);
        TempData["Notice"] = "Configuração de envio de arquivos salva.";
        return RedirectToPage();
    }
}
