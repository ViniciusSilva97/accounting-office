using System.ComponentModel.DataAnnotations;
using AccountingOffice.Application.Offices;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[Authorize(Roles = nameof(TeamRole.Admin))]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FiscalAutomationApprovalModel(IFiscalAutomationApprovalService approvals) : PageModel
{
    public FiscalAutomationApprovalView State { get; private set; } = null!;
    public Guid ClientId { get; private set; }
    public bool IsPreview { get; private set; }
    [BindProperty] public int RuleVersion { get; set; }
    [BindProperty] public int DecisionVersion { get; set; }
    [BindProperty, StringLength(500)] public string? Reason { get; set; }
    [BindProperty] public bool Confirmed { get; set; }
    [BindProperty] public Guid? TemplateRevisionId { get; set; }
    [BindProperty] public Guid? ChecklistRevisionId { get; set; }
    [BindProperty] public string? Timezone { get; set; }
    public string Name(Guid id) => State.Names.GetValueOrDefault(id)
        ?? State.Configuration.Names.GetValueOrDefault(id) ?? "Membro indisponível";
    public string LocalTime(DateTimeOffset value) => OfficeTimeZoneResolver.Format(value, State.Configuration.TimeZone);

    public async Task OnGetAsync(Guid id, int pagina = 1, CancellationToken ct = default)
    {
        if (!ModelState.IsValid) throw new DomainValidationException("Confira os dados da consulta.");
        ClientId = id;
        State = await approvals.ReadAsync(ActorId, id, pagina, ct);
        RuleVersion = State.Configuration.Recurrence?.Version ?? 0;
        DecisionVersion = State.DecisionVersion;
    }

    public async Task<IActionResult> OnPostPreviewAsync(Guid id, CancellationToken ct)
    {
        ClientId = id;
        try
        {
            RequireValidInput();
            State = await approvals.PreviewAsync(ActorId, id, RuleVersion, DecisionVersion, Reason ?? "", ct);
            IsPreview = true;
            return Page();
        }
        catch (DomainConflictException error) { return Refresh(id, error.Message); }
        catch (DomainValidationException error) { return await InvalidAsync(id, error.Message, ct); }
    }

    public async Task<IActionResult> OnPostApproveAsync(Guid id, CancellationToken ct)
    {
        ClientId = id;
        try
        {
            RequireValidInput();
            await approvals.ApproveAsync(ActorId, id, RuleVersion, DecisionVersion,
                new(TemplateRevisionId, ChecklistRevisionId), Timezone ?? "", Reason ?? "", Confirmed, ct);
            return Refresh(id, "Autorização preparada e registrada. Nenhuma execução automática foi agendada.");
        }
        catch (DomainConflictException error) { return Refresh(id, error.Message); }
        catch (DomainValidationException error) { return await InvalidAsync(id, error.Message, ct); }
    }

    public async Task<IActionResult> OnPostRevokeAsync(Guid id, CancellationToken ct)
    {
        ClientId = id;
        try
        {
            RequireValidInput();
            await approvals.RevokeAsync(ActorId, id, DecisionVersion, Reason ?? "", ct);
            return Refresh(id, "Autorização revogada. Configuração e recibos assistidos foram preservados.");
        }
        catch (DomainConflictException error) { return Refresh(id, error.Message); }
        catch (DomainValidationException error) { return await InvalidAsync(id, error.Message, ct); }
    }

    private Guid ActorId => CurrentUser.TeamMemberId(User);
    private void RequireValidInput()
    {
        if (!ModelState.IsValid) throw new DomainValidationException("Confira os campos e o motivo de até 500 caracteres.");
    }
    private async Task<IActionResult> InvalidAsync(Guid id, string message, CancellationToken ct)
    {
        ModelState.AddModelError(string.Empty, message);
        State = await approvals.ReadAsync(ActorId, id, 1, ct);
        // Do not silently replace a stale submitted version or turn a failed confirmation into a fresh approval.
        return Page();
    }
    private IActionResult Refresh(Guid id, string message)
    { TempData["Notice"] = message; return RedirectToPage(new { id }); }
}
