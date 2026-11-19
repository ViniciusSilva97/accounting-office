using System.ComponentModel.DataAnnotations;
using System.Globalization;
using AccountingOffice.Application.Offices;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[Authorize(Roles = nameof(TeamRole.Admin))]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FiscalTemplateModel(IFiscalTemplateCatalog catalog) : PageModel
{
    [BindProperty] public TemplateInput Input { get; set; } = new();
    public FiscalTemplateSnapshot? Preview { get; private set; }
    public FiscalTemplateHistory? History { get; private set; }
    public string LocalTime(DateTimeOffset value) =>
        OfficeTimeZoneResolver.Format(value, History?.TimeZone ?? TimeZoneInfo.Utc);

    public async Task OnGetAsync(Guid? id, int pagina = 1, CancellationToken ct = default)
    {
        if (id is null)
        {
            Input.TemplateId = Guid.NewGuid();
            return;
        }
        History = await catalog.GetAsync(CurrentUser.TeamMemberId(User), id.Value, pagina, ct);
        var latest = History.Latest;
        Input = new()
        {
            TemplateId = latest.TemplateId, ExpectedRevision = latest.Revision,
            Name = latest.Name, Service = latest.Service, Profile = latest.Profile,
            EffectiveFrom = latest.EffectiveFrom == new DateOnly(9999, 12, 1) ? "" :
                latest.EffectiveFrom.AddMonths(1).ToString("yyyy-MM", CultureInfo.InvariantCulture),
            ReviewTitle = latest.Checklist.ReviewTitle, PendingTitle = latest.Checklist.PendingTitle,
            ReleaseTitle = latest.Checklist.ReleaseTitle,
        };
    }

    public Task<IActionResult> OnPostPreviewAsync(CancellationToken ct) => SubmitAsync(false, ct);
    public Task<IActionResult> OnPostPublishAsync(CancellationToken ct) => SubmitAsync(true, ct);

    public async Task<IActionResult> OnPostEditAsync(CancellationToken ct)
    {
        if (Input.ExpectedRevision > 0)
            History = await catalog.GetAsync(CurrentUser.TeamMemberId(User), Input.TemplateId, 1, ct);
        return Page();
    }

    private async Task<IActionResult> SubmitAsync(bool publish, CancellationToken ct)
    {
        var actorId = CurrentUser.TeamMemberId(User);
        if (Input.ExpectedRevision > 0)
            History = await catalog.GetAsync(actorId, Input.TemplateId, 1, ct);
        if (!ModelState.IsValid)
            return Page();
        try
        {
            if (Input.EffectiveFrom.Length != 7 || !DateOnly.TryParseExact(Input.EffectiveFrom + "-01",
                "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var period))
                throw new DomainValidationException("Informe a competência inicial no formato ano e mês.");
            var draft = new FiscalTemplateDraft(Input.TemplateId, Input.ExpectedRevision, Input.Name,
                Input.Service, Input.Profile, period,
                new FiscalChecklist(Input.ReviewTitle, Input.PendingTitle, Input.ReleaseTitle));
            if (!publish)
            {
                Preview = await catalog.PreviewAsync(actorId, draft, ct);
                return Page();
            }
            await catalog.PublishAsync(actorId, draft, ct);
            TempData["Notice"] = "Revisão publicada no catálogo. As competências existentes não foram alteradas.";
            return RedirectToPage(new { id = Input.TemplateId });
        }
        catch (DomainValidationException error)
        {
            ModelState.AddModelError(string.Empty, error.Message);
            return Page();
        }
        catch (DomainConflictException error)
        {
            Response.StatusCode = StatusCodes.Status409Conflict;
            ModelState.AddModelError(string.Empty, error.Message);
            return Page();
        }
    }

    public sealed class TemplateInput
    {
        public Guid TemplateId { get; set; }
        [Range(0, int.MaxValue)] public int ExpectedRevision { get; set; }
        [Required, StringLength(FiscalTemplateRevision.MaxLabelLength)] public string Name { get; set; } = "";
        [Required, StringLength(FiscalTemplateRevision.MaxLabelLength)] public string Service { get; set; } = "";
        [Required, StringLength(FiscalTemplateRevision.MaxLabelLength)] public string Profile { get; set; } = "";
        [Required, StringLength(7)] public string EffectiveFrom { get; set; } = "";
        [Required, StringLength(FiscalChecklist.MaxTitleLength)]
        public string ReviewTitle { get; set; } = FiscalChecklist.DefaultReviewTitle;
        [Required, StringLength(FiscalChecklist.MaxTitleLength)]
        public string PendingTitle { get; set; } = FiscalChecklist.DefaultPendingTitle;
        [Required, StringLength(FiscalChecklist.MaxTitleLength)]
        public string ReleaseTitle { get; set; } = FiscalChecklist.DefaultReleaseTitle;
    }
}
