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

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        OpeningEnabled = await settings.ReadAsync(CurrentUser.TeamMemberId(User), cancellationToken);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || OpeningEnabled is not { } enabled)
        {
            ModelState.AddModelError(nameof(OpeningEnabled), "Escolha uma opção para novas solicitações.");
            return Page();
        }

        await settings.SetOpeningAsync(CurrentUser.TeamMemberId(User), enabled, cancellationToken);
        TempData["Notice"] = "Configuração de solicitações salva.";
        return RedirectToPage();
    }
}
