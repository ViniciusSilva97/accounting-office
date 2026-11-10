using System.ComponentModel.DataAnnotations;
using AccountingOffice.Api.Assistant;
using AccountingOffice.Application.Routines;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Assistant;

[Authorize(Policy = "OfficeMember")]
public sealed class IndexModel(
    OfficeAssistantSettings settings,
    OllamaAssistantClient ollama,
    IFiscalPortfolioQuery portfolio) : PageModel
{
    [BindProperty]
    [StringLength(400, ErrorMessage = "Digite uma pergunta de até 400 caracteres.")]
    public string? Question { get; set; }

    public OfficeAssistantState State { get; private set; } = new(false, false);
    public string? Answer { get; private set; }
    public IReadOnlyList<FiscalPortfolioRow>? Deadlines { get; private set; }
    public FiscalResponsibility Responsibility { get; private set; }
    public FiscalPortfolioView DeadlineView { get; private set; } = FiscalPortfolioView.Upcoming;

    public async Task OnGetAsync(CancellationToken ct) =>
        State = await settings.ReadAsync(CurrentUser.TeamMemberId(User), ct);

    public async Task<IActionResult> OnPostToggleAsync(bool? enabled, CancellationToken ct)
    {
        if (!ModelState.IsValid || enabled is null)
            return BadRequest();

        await settings.SetEnabledAsync(CurrentUser.TeamMemberId(User), enabled.Value, ct);
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostAskAsync(CancellationToken ct)
    {
        await OnGetAsync(ct);
        if (!State.Enabled)
            return RedirectToPage();

        if (string.IsNullOrWhiteSpace(Question))
            ModelState.AddModelError(nameof(Question), "Digite uma pergunta sobre o sistema.");
        if (!ModelState.IsValid)
            return Page();

        var reply = await ollama.AnswerAsync(Question!.Trim(), ct);
        if (reply is { DeadlineView: { } view, Responsibility: { } responsibility })
            return await ShowDeadlinesAsync(view, responsibility, ct);

        Answer = reply?.Text;
        if (string.IsNullOrWhiteSpace(Answer))
            ModelState.AddModelError(string.Empty, "O assistente local está indisponível. Confira se o Ollama e o modelo estão prontos.");
        return Page();
    }

    public async Task<IActionResult> OnPostDeadlinesAsync(FiscalResponsibility responsabilidade, bool atrasados,
        bool hoje, CancellationToken ct)
    {
        if (!ModelState.IsValid || !Enum.IsDefined(responsabilidade) || (atrasados && hoje))
            return BadRequest();

        var view = atrasados ? FiscalPortfolioView.Overdue : FiscalPortfolioView.Upcoming;
        if (hoje)
            view = FiscalPortfolioView.Today;
        return await ShowDeadlinesAsync(view, responsabilidade, ct);
    }

    private async Task<IActionResult> ShowDeadlinesAsync(FiscalPortfolioView view, FiscalResponsibility responsibility, CancellationToken ct)
    {
        var actorId = CurrentUser.TeamMemberId(User);
        State = await settings.ReadAsync(actorId, ct);
        if (!State.Enabled)
            return RedirectToPage();

        var snapshot = await portfolio.ReadAsync(actorId, null, view, ct);
        DeadlineView = view;
        Responsibility = responsibility;
        Deadlines = FiscalPortfolioFilters.ByResponsibility(snapshot.Rows, responsibility, actorId).Take(10).ToArray();
        return Page();
    }
}
