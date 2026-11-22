using System.ComponentModel.DataAnnotations;
using System.Globalization;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Offices;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Routines;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FiscalObligationModel(IFiscalObligationService obligations, IApplicationClock clock) : PageModel
{
    [BindProperty] public ObligationInput Input { get; set; } = new();
    public FiscalObligationDetail State { get; private set; } = null!;
    public Guid ClientId { get; private set; }
    public string Name(Guid? id) => id is { } person ? State.Names.GetValueOrDefault(person) ?? "Membro indisponível" : "Sem responsável";
    public string LocalTime(DateTimeOffset value) => OfficeTimeZoneResolver.Format(value, State.TimeZone);
    public async Task OnGetAsync(Guid clientId, Guid? id, string? competencia, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new DomainValidationException("Confira os dados da consulta.");
        ClientId = clientId; State = await obligations.ReadAsync(ActorId, clientId, id, ct);
        var item = State.Obligation;
        var today = clock.Today(State.TimeZone.Id);
        var month = item?.Period ?? (string.IsNullOrEmpty(competencia) ? new(today.Year, today.Month, 1) : FiscalObligationsModel.ParseMonth(competencia));
        Input = new() { Id = item?.Id ?? Guid.NewGuid(), Version = item?.Version ?? 0, Period = month.ToString("yyyy-MM"),
            Title = item?.Title ?? "", DueDate = item?.DueDate.ToString("yyyy-MM-dd"), AssigneeId = item?.AssigneeId, Reference = item?.Reference };
    }
    public async Task<IActionResult> OnPostSaveAsync(Guid clientId, Guid? id, CancellationToken ct)
    {
        ClientId = clientId;
        try
        {
            ValidateInput();
            if (id.HasValue && id.Value != Input.Id) throw new DomainValidationException("O formulário corresponde a outra obrigação.");
            if (Input.DueDate?.Length != 10 || !DateOnly.TryParseExact(Input.DueDate, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var due)) throw new DomainValidationException("Informe uma data de vencimento válida.");
            await obligations.SaveAsync(ActorId, clientId, new(Input.Id, Input.Version, FiscalObligationsModel.ParseMonth(Input.Period),
                Input.Title ?? "", due, Input.AssigneeId, Input.Reference, Input.Reason), ct);
            TempData["Notice"] = "Planejamento da obrigação registrado.";
            return RedirectToPage(new { clientId, id = Input.Id });
        }
        catch (DomainConflictException error) { TempData["Notice"] = error.Message; return RedirectToPage(new { clientId, id }); }
        catch (DomainValidationException error)
        { ModelState.AddModelError(string.Empty, error.Message); State = await obligations.ReadAsync(ActorId, clientId, id, ct); return Page(); }
    }
    public async Task<IActionResult> OnPostTransitionAsync(Guid clientId, Guid id, int version, FiscalObligationStatus status, string? reason, CancellationToken ct)
    {
        ValidateInput();
        try { await obligations.TransitionAsync(ActorId, clientId, id, version, status, reason ?? "", ct); TempData["Notice"] = "Situação registrada no histórico."; }
        catch (DomainException error) when (error is DomainConflictException or DomainValidationException) { TempData["Notice"] = error.Message; }
        return RedirectToPage(new { clientId, id });
    }
    private Guid ActorId => CurrentUser.TeamMemberId(User);
    private void ValidateInput() { if (!ModelState.IsValid) throw new DomainValidationException("Confira os campos do formulário."); }
    public sealed class ObligationInput
    {
        public Guid Id { get; set; }
        [Range(0, int.MaxValue)] public int Version { get; set; }
        public string? Period { get; set; }
        [StringLength(160)] public string? Title { get; set; }
        public string? DueDate { get; set; }
        public Guid? AssigneeId { get; set; }
        [StringLength(500)] public string? Reference { get; set; }
        [StringLength(1000)] public string? Reason { get; set; }
    }
}
