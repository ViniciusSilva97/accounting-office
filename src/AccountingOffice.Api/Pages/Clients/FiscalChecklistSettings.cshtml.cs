using System.ComponentModel.DataAnnotations;
using AccountingOffice.Application.Routines;
using AccountingOffice.Application.Offices;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[Authorize(Roles = nameof(TeamRole.Admin))]
public sealed class FiscalChecklistSettingsModel(IFiscalChecklistSettings settings) : PageModel
{
    public FiscalChecklistRevisionHistory History { get; private set; } = new(TimeZoneInfo.Utc, []);
    public string LocalTime(DateTimeOffset value) => OfficeTimeZoneResolver.Format(value, History.TimeZone);

    [BindProperty]
    public ChecklistInput Input { get; set; } = new();

    public async Task OnGetAsync(CancellationToken ct)
    {
        var checklist = await settings.ReadAsync(CurrentUser.TeamMemberId(User), ct);
        History = await settings.ReadHistoryAsync(CurrentUser.TeamMemberId(User), ct);
        Input = new ChecklistInput
        {
            ReviewTitle = checklist.ReviewTitle,
            PendingTitle = checklist.PendingTitle,
            ReleaseTitle = checklist.ReleaseTitle,
        };
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            History = await settings.ReadHistoryAsync(CurrentUser.TeamMemberId(User), ct);
            return Page();
        }

        await settings.UpdateAsync(CurrentUser.TeamMemberId(User),
            new FiscalChecklist(Input.ReviewTitle, Input.PendingTitle, Input.ReleaseTitle), ct);
        TempData["Notice"] = "Padrão fiscal atualizado para novas rotinas que o utilizarem.";
        return RedirectToPage();
    }

    public sealed class ChecklistInput
    {
        [Required(ErrorMessage = "Informe o nome da etapa de conferência.")]
        [StringLength(FiscalChecklist.MaxTitleLength)]
        public string ReviewTitle { get; set; } = "";

        [Required(ErrorMessage = "Informe o nome da etapa de pendências.")]
        [StringLength(FiscalChecklist.MaxTitleLength)]
        public string PendingTitle { get; set; } = "";

        [Required(ErrorMessage = "Informe o nome da etapa de liberação.")]
        [StringLength(FiscalChecklist.MaxTitleLength)]
        public string ReleaseTitle { get; set; } = "";
    }
}

