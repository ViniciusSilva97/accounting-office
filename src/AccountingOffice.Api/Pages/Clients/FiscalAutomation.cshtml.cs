using System.ComponentModel.DataAnnotations;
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
public sealed class FiscalAutomationModel(IFiscalAutomationService automation) : PageModel
{
    [BindProperty] public AutomationInput Input { get; set; } = new();
    [BindProperty] public Guid PreparationId { get; set; }
    [BindProperty] public Guid? TemplateRevisionId { get; set; }
    [BindProperty] public Guid? ChecklistRevisionId { get; set; }
    [BindProperty] public string? Timezone { get; set; }
    [BindProperty] public bool Confirmed { get; set; }
    public FiscalAutomationView State { get; private set; } = null!;
    public Guid ClientId { get; private set; }
    public bool IsPreview { get; private set; }
    public string LocalTime(DateTimeOffset? time) => time.HasValue
        ? OfficeTimeZoneResolver.Format(time.Value, State.Preparation.Configuration.TimeZone) : "Ainda não registrado";
    public string Name(Guid id) => State.Preparation.Names.GetValueOrDefault(id)
        ?? State.Preparation.Configuration.Names.GetValueOrDefault(id) ?? "Membro indisponível";
    public async Task OnGetAsync(Guid id, int pagina = 1, CancellationToken ct = default)
    {
        if (!ModelState.IsValid) throw new DomainValidationException("Confira os dados da consulta.");
        ClientId = id; State = await automation.ReadAsync(ActorId, id, pagina, ct);
        Input = new() { RuleVersion = State.Preparation.Configuration.Recurrence?.Version ?? 0,
            PreparationVersion = State.Preparation.DecisionVersion, PolicyVersion = State.Policy?.Version ?? 0,
            Day = State.Authorization?.Day ?? 1, Hour = State.Authorization?.Hour ?? 9,
            Minute = State.Authorization?.Minute ?? 0, MaximumOverdueMonths = State.Authorization?.MaximumOverdueMonths ?? 0 };
    }
    public async Task<IActionResult> OnPostPreviewAsync(Guid id, CancellationToken ct)
    {
        ClientId = id;
        try
        {
            ValidateInput(); State = await automation.PreviewAsync(ActorId, id, Draft(), ct);
            IsPreview = true; return Page();
        }
        catch (DomainException error) when (error is DomainConflictException or DomainValidationException)
        { return await InvalidAsync(id, error.Message, ct); }
    }
    public async Task<IActionResult> OnPostActivateAsync(Guid id, CancellationToken ct)
    {
        ClientId = id;
        try
        {
            ValidateInput();
            await automation.ActivateAsync(ActorId, id, Draft(), PreparationId,
                new(TemplateRevisionId, ChecklistRevisionId), Timezone ?? "", Confirmed, ct);
            return Refresh(id, "Autorização operacional registrada. A execução depende do processador habilitado na instalação e do horário conferido.");
        }
        catch (DomainException error) when (error is DomainConflictException or DomainValidationException)
        { return await InvalidAsync(id, error.Message, ct); }
    }
    public async Task<IActionResult> OnPostPauseAsync(Guid id, int version, CancellationToken ct)
    {
        ValidateInput();
        try { await automation.PauseAsync(ActorId, id, version, ct); return Refresh(id, "Automação pausada. O mês pendente e o histórico foram preservados."); }
        catch (DomainConflictException error) { return Refresh(id, error.Message); }
    }
    public static string Status(FiscalAutomationStatus status) => status switch
    { FiscalAutomationStatus.Active => "Autorizada", FiscalAutomationStatus.Paused => "Pausada", FiscalAutomationStatus.Processing => "Tentativa em processamento",
        FiscalAutomationStatus.Failed => "Limite de tentativas atingido", _ => "Exige revisão" };
    public static string Failure(FiscalAutomationFailure failure) => failure switch
    {
        FiscalAutomationFailure.None => "Sem bloqueio", FiscalAutomationFailure.ConfigurationChanged => "Configuração assistida alterada ou pausada",
        FiscalAutomationFailure.PreparationChanged => "Preparação alterada ou revogada", FiscalAutomationFailure.ActorUnavailable => "Aprovador ou autorizador indisponível",
        FiscalAutomationFailure.ResponsibleUnavailable => "Responsável sem acesso de alteração", FiscalAutomationFailure.ClientUnavailable => "Cliente indisponível",
        FiscalAutomationFailure.OfficeUnavailable => "Escritório indisponível", FiscalAutomationFailure.SourceChanged => "Revisão do modelo não aprovada",
        FiscalAutomationFailure.TimezoneChanged => "Fuso alterado", FiscalAutomationFailure.BacklogExceeded => "Limite de meses atrasados excedido",
        FiscalAutomationFailure.LeaseExpired => "Tentativa interrompida; concessão de processamento expirou",
        FiscalAutomationFailure.PeriodLimit => "Limite de competência atingido", _ => "Falha técnica; nenhuma geração parcial confirmada",
    };
    public static string Outcome(FiscalAutomationOutcome outcome) => outcome switch
    { FiscalAutomationOutcome.Created => "Rotina criada", FiscalAutomationOutcome.Existing => "Rotina existente preservada",
        FiscalAutomationOutcome.Blocked => "Bloqueio para revisão", FiscalAutomationOutcome.LeaseExpired => "Tentativa interrompida", _ => "Falha técnica" };
    private Guid ActorId => CurrentUser.TeamMemberId(User);
    private FiscalAutomationDraft Draft() => new(Input.RuleVersion, Input.PreparationVersion, Input.PolicyVersion,
        Input.Day, Input.Hour, Input.Minute, Input.MaximumOverdueMonths, Input.Reason ?? "");
    private void ValidateInput() { if (!ModelState.IsValid) throw new DomainValidationException("Confira calendário, versões e motivo."); }
    private async Task<IActionResult> InvalidAsync(Guid id, string message, CancellationToken ct)
    { ModelState.AddModelError(string.Empty, message); State = await automation.ReadAsync(ActorId, id, 1, ct); return Page(); }
    private IActionResult Refresh(Guid id, string message) { TempData["Notice"] = message; return RedirectToPage(new { id }); }
    public sealed class AutomationInput
    {
        [Range(0, int.MaxValue)] public int RuleVersion { get; set; }
        [Range(0, int.MaxValue)] public int PreparationVersion { get; set; }
        [Range(0, int.MaxValue)] public int PolicyVersion { get; set; }
        [Range(1, 28)] public int Day { get; set; } = 1;
        [Range(0, 23)] public int Hour { get; set; } = 9;
        [Range(0, 59)] public int Minute { get; set; }
        [Range(0, 2)] public int MaximumOverdueMonths { get; set; }
        [StringLength(500)] public string? Reason { get; set; }
    }
}
