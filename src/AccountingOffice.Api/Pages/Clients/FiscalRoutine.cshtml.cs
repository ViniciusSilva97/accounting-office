using System.Globalization;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Offices;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Domain.ServiceRequests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FiscalRoutineModel(
    GetClientHandler getClient,
    IFiscalRoutineService routines,
    OfficeTimeZoneResolver timezone,
    IApplicationClock clock) : PageModel
{
    public ClientSnapshot Client { get; private set; } = null!;
    public FiscalRoutineOverview Overview { get; private set; } = null!;
    public FiscalRoutineModelPreview? ModelPreview { get; private set; }
    public Guid NewPendingItemId { get; } = Guid.NewGuid();
    public Guid NewJustificationId { get; } = Guid.NewGuid();
    public DateOnly Today { get; private set; }
    public TimeZoneInfo TimeZone { get; private set; } = TimeZoneInfo.Utc;
    public string Competencia { get; private set; } = string.Empty;
    public bool CanChange => !User.IsInRole(TeamRole.Viewer.ToString());
    public Guid ActorId => CurrentUser.TeamMemberId(User);

    public string? PortfolioReturnUrl
    {
        get
        {
            var candidate = Request.Query["carteira"].ToString();
            var portfolio = Url.Page("/Clients/FiscalPortfolio");
            return portfolio is not null && Url.IsLocalUrl(candidate)
                && (candidate == portfolio || candidate.StartsWith(portfolio + "?", StringComparison.Ordinal))
                ? candidate
                : null;
        }
    }

    public async Task OnGetAsync(Guid id, string? competencia, CancellationToken ct,
        Guid? modelo = null, string? filtroModelo = null)
    {
        if (!ModelState.IsValid)
            throw new DomainValidationException("Confira os dados do modelo e da competência.");
        var actorId = CurrentUser.TeamMemberId(User);
        Client = await getClient.HandleAsync(actorId, id, ct);
        var zone = await timezone.ResolveForClientAsync(id, ct);
        TimeZone = zone;
        Today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.UtcNow, zone).DateTime);
        if (string.IsNullOrEmpty(competencia))
            competencia = Today.ToString("yyyy-MM", CultureInfo.InvariantCulture);

        var period = ParsePeriod(competencia);
        Competencia = period.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        Overview = await routines.GetAsync(actorId, id, period, ct);
        if (Overview.Routine is null && CanChange)
            ModelPreview = await routines.PreviewStartAsync(actorId, id, period, modelo, filtroModelo, ct);
    }

    public async Task<IActionResult> OnPostStartAsync(Guid id, string? competencia, CancellationToken ct,
        bool confirmModel = false, Guid? templateRevisionId = null, Guid? checklistRevisionId = null, Guid? modelo = null)
    {
        if (!ModelState.IsValid || (!confirmModel && (templateRevisionId.HasValue || checklistRevisionId.HasValue || modelo.HasValue)))
            throw new DomainValidationException("Confira uma prévia válida do modelo antes de confirmar.");
        var period = ParsePeriod(competencia);
        try
        {
            if (confirmModel)
                await routines.StartAsync(ActorId, id, period, new(templateRevisionId, checklistRevisionId), ct);
            else
                await routines.StartAsync(ActorId, id, period, ct);
        }
        catch (DomainConflictException error)
        {
            TempData["Notice"] = error.Message;
        }
        return RedirectToPage(new { id, competencia, modelo, carteira = PortfolioReturnUrl });
    }

    public async Task<IActionResult> OnPostPlanAsync(Guid id, string? competencia, Guid? assigneeId,
        DateOnly? dueDate, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            throw new DomainValidationException("Informe um responsável e uma data válidos.");

        var period = ParsePeriod(competencia);
        await routines.PlanAsync(CurrentUser.TeamMemberId(User), id, period, assigneeId, dueDate, ct);
        return RedirectToPage(new { id, competencia, carteira = PortfolioReturnUrl });
    }

    public async Task<IActionResult> OnPostReviewerAsync(Guid id, string? competencia, Guid? reviewerId, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            throw new DomainValidationException("Selecione um revisor válido.");

        await routines.AssignReviewerAsync(ActorId, id, ParsePeriod(competencia), reviewerId, ct);
        return RedirectToPage(new { id, competencia, carteira = PortfolioReturnUrl });
    }

    public async Task<IActionResult> OnPostJustifyDelayAsync(Guid id, string? competencia, Guid justificationId,
        string? reason, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            throw new DomainValidationException("Confira os dados da justificativa.");
        var period = ParsePeriod(competencia);
        await routines.JustifyDelayAsync(CurrentUser.TeamMemberId(User), id, period, justificationId, reason, ct);
        TempData["Notice"] = "Justificativa de atraso registrada.";
        return RedirectToPage(new { id, competencia, carteira = PortfolioReturnUrl });
    }

    public string LocalTime(DateTimeOffset instant) =>
        TimeZoneInfo.ConvertTime(instant, TimeZone).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    public async Task<IActionResult> OnPostOpenPendingAsync(Guid id, string? competencia, Guid itemId,
        string? title, CancellationToken ct)
    {
        var period = ParsePeriod(competencia);
        await routines.OpenPendingItemAsync(CurrentUser.TeamMemberId(User), id, period, itemId, title, ct);
        return RedirectToPage(new { id, competencia, carteira = PortfolioReturnUrl });
    }

    public async Task<IActionResult> OnPostResolvePendingAsync(Guid id, string? competencia, Guid itemId,
        CancellationToken ct)
    {
        var period = ParsePeriod(competencia);
        await routines.ResolvePendingItemAsync(CurrentUser.TeamMemberId(User), id, period, itemId, ct);
        return RedirectToPage(new { id, competencia, carteira = PortfolioReturnUrl });
    }

    public async Task<IActionResult> OnPostCompleteAsync(Guid id, string? competencia, FiscalRoutineStep? step, CancellationToken ct)
    {
        if (!ModelState.IsValid || step is null)
            throw new DomainValidationException("Informe uma etapa fiscal válida.");

        var period = ParsePeriod(competencia);
        await routines.CompleteAsync(CurrentUser.TeamMemberId(User), id, period, step.Value, ct);
        return RedirectToPage(new { id, competencia, carteira = PortfolioReturnUrl });
    }

    public async Task<IActionResult> OnPostRecordExternalProcessingAsync(
        Guid id, string? competencia, string? reference, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            throw new DomainValidationException("Confira os dados da apuração externa.");

        var period = ParsePeriod(competencia);
        await routines.RecordExternalProcessingAsync(ActorId, id, period, reference, ct);
        return RedirectToPage(new { id, competencia, carteira = PortfolioReturnUrl });
    }

    public async Task<IActionResult> OnPostRecordDeliveryAsync(
        Guid id, string? competencia, Guid versionId, string? recipient, DateOnly? deliveredOn, OfficeIntakeChannel? channel,
        string? reference, CancellationToken ct)
    {
        if (!ModelState.IsValid || deliveredOn is null || channel is null)
            throw new DomainValidationException("Confira a versão, a data e o canal da entrega.");

        var period = ParsePeriod(competencia);
        await routines.RecordDeliveryAsync(new RecordFiscalDeliveryCommand(
            ActorId, id, period, versionId, recipient, deliveredOn.Value, channel.Value, reference), ct);
        return RedirectToPage(new { id, competencia, carteira = PortfolioReturnUrl });
    }

    private static DateOnly ParsePeriod(string? value)
    {
        if (value?.Length != 7 || !DateOnly.TryParseExact(value + "-01", "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            throw new DomainValidationException("Informe a competência no formato ano e mês.");

        return date;
    }
}

