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
public sealed class FiscalRecurrenceModel(IFiscalRecurrenceService recurrence) : PageModel
{
    [BindProperty] public RecurrenceInput Input { get; set; } = new();
    [BindProperty] public Guid? TemplateRevisionId { get; set; }
    [BindProperty] public Guid? ChecklistRevisionId { get; set; }
    public FiscalRecurrenceView State { get; private set; } = null!;
    public Guid ClientId { get; private set; }
    public bool IsConfigurationPreview { get; private set; }
    public string LocalTime(DateTimeOffset value) => OfficeTimeZoneResolver.Format(value, State.TimeZone);
    public string Name(Guid id) => State.Names.GetValueOrDefault(id) ?? "Membro indisponível";

    public async Task OnGetAsync(Guid id, string? competencia, Guid? modelo, string? filtroModelo,
        int pagina = 1, CancellationToken ct = default)
    {
        if (!ModelState.IsValid) throw new DomainValidationException("Confira os dados da consulta.");
        ClientId = id;
        State = await recurrence.ReadAsync(ActorId, id, string.IsNullOrEmpty(competencia) ? null : ParsePeriod(competencia),
            Request.Query.ContainsKey("modelo") ? new(modelo) : null, pagina, ct, filtroModelo);
        Input = new()
        {
            ExpectedVersion = State.Recurrence?.Version ?? 0,
            Period = State.Period.ToString("yyyy-MM", CultureInfo.InvariantCulture),
            ResponsibleId = State.Recurrence?.ResponsibleId ?? Guid.Empty,
            TemplateId = State.Model.Origin?.TemplateId,
            Enabled = State.Recurrence?.Status == FiscalRecurrenceStatus.Active,
        };
    }

    public async Task<IActionResult> OnPostPreviewAsync(Guid id, CancellationToken ct)
    {
        ClientId = id;
        if (!ModelState.IsValid) { await LoadDefaultAsync(id, ct); return Page(); }
        try
        {
            State = await recurrence.PreviewAsync(ActorId, id, Draft(), ct);
            IsConfigurationPreview = true;
            return Page();
        }
        catch (DomainConflictException error) { return Refresh(id, error.Message); }
        catch (DomainException error) when (error is DomainValidationException or DomainNotFoundException)
        {
            ModelState.AddModelError(string.Empty, error.Message);
            await LoadDefaultAsync(id, ct);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostSaveAsync(Guid id, CancellationToken ct)
    {
        ClientId = id;
        if (!ModelState.IsValid) { await LoadDefaultAsync(id, ct); return Page(); }
        try
        {
            await recurrence.SaveAsync(ActorId, id, Draft(), new(TemplateRevisionId, ChecklistRevisionId), ct);
            return Refresh(id, "Configuração salva. A recorrência é assistida: cada competência exige confirmação.");
        }
        catch (DomainConflictException error) { return Refresh(id, error.Message); }
        catch (DomainValidationException error)
        {
            ModelState.AddModelError(string.Empty, error.Message);
            await LoadDefaultAsync(id, ct);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostPauseAsync(Guid id, int version, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new DomainValidationException("Confira a versão da recorrência.");
        try { await recurrence.PauseAsync(ActorId, id, version, ct); return Refresh(id, "Recorrência pausada. A próxima competência foi preservada."); }
        catch (DomainConflictException error) { return Refresh(id, error.Message); }
    }

    public async Task<IActionResult> OnPostExecuteAsync(Guid id, int version, string? period, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new DomainValidationException("Confira os dados da execução.");
        try
        {
            var run = await recurrence.ExecuteAsync(ActorId, id, version, ParsePeriod(period),
                new(TemplateRevisionId, ChecklistRevisionId), ct);
            return Refresh(id, run.Outcome == FiscalRecurrenceOutcome.Blocked
                ? "Execução bloqueada e registrada. Revise a configuração antes de retomar."
                : "Geração conferida. Recibo registrado e próxima competência atualizada.");
        }
        catch (DomainConflictException error) { return Refresh(id, error.Message); }
    }

    public static string Status(FiscalRecurrenceStatus status) => status switch
    { FiscalRecurrenceStatus.Active => "Ativa para execução assistida", FiscalRecurrenceStatus.Paused => "Pausada", _ => "Exige revisão" };
    public static string Outcome(FiscalRecurrenceOutcome outcome) => outcome switch
    { FiscalRecurrenceOutcome.Created => "Rotina criada", FiscalRecurrenceOutcome.Existing => "Rotina já existente", _ => "Execução bloqueada" };
    public static string Failure(FiscalRecurrenceFailure failure) => failure switch
    {
        FiscalRecurrenceFailure.ClientUnavailable => "Cliente não está ativo ou em onboarding",
        FiscalRecurrenceFailure.ResponsibleUnavailable => "Responsável perdeu acesso ou está indisponível",
        FiscalRecurrenceFailure.ModelChanged => "Modelo alterado após a prévia",
        _ => "Sem bloqueio",
    };
    private Guid ActorId => CurrentUser.TeamMemberId(User);
    private FiscalRecurrenceDraft Draft() => new(Input.ExpectedVersion, ParsePeriod(Input.Period), Input.ResponsibleId,
        Input.TemplateId, Input.Enabled, Input.Reason);
    private async Task LoadDefaultAsync(Guid id, CancellationToken ct) =>
        State = await recurrence.ReadAsync(ActorId, id, null, null, 1, ct);
    private IActionResult Refresh(Guid id, string notice)
    { TempData["Notice"] = notice; return RedirectToPage(new { id }); }
    private static DateOnly ParsePeriod(string? value)
    {
        if (value?.Length != 7 || !DateOnly.TryParseExact(value + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var period))
            throw new DomainValidationException("Informe a competência no formato ano e mês.");
        return period;
    }
    public sealed class RecurrenceInput
    {
        [Range(0, int.MaxValue)] public int ExpectedVersion { get; set; }
        // Requiredness is checked by ParsePeriod only for configuration handlers.
        public string? Period { get; set; }
        public Guid ResponsibleId { get; set; }
        public Guid? TemplateId { get; set; }
        public bool Enabled { get; set; }
        [StringLength(500, ErrorMessage = "Use até 500 caracteres para o motivo.")] public string? Reason { get; set; }
    }
}
