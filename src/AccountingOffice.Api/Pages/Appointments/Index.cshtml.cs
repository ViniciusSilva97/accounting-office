using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Application.Offices;
using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Appointments;

[Authorize(Policy = "OfficeMember")]
public sealed class IndexModel(IAppointmentService appointments, IAppointmentReceptionService reception, IApplicationClock clock,
    IAppointmentParticipantService participants,
    Microsoft.Extensions.Options.IOptions<AccountingOffice.Infrastructure.Recordings.RecordingCaptureOptions> recordings) : PageModel
{
    public bool HistoryEnabled => recordings.Value.HistoryEnabled && CanChange;
    public IReadOnlyList<AppointmentGuestInvitation> MyInvitations { get; private set; } = [];
    public AppointmentOverview Overview { get; private set; } = new(TimeZoneInfo.Utc, [], []);
    public bool CanChange => !User.IsInRole(TeamRole.Viewer.ToString());
    public DateTimeOffset Now => clock.UtcNow;
    public Guid ActorId => CurrentUser.TeamMemberId(User);
    public string LocalTime(DateTimeOffset instant) => OfficeTimeZoneResolver.Format(instant, Overview.TimeZone);
    public string StatusLabel(AppointmentRow row) => row.Status switch
    {
        AppointmentStatus.Confirmed => "Confirmado",
        AppointmentStatus.Cancelled => "Cancelado",
        _ => row.StartsAt <= Now ? "Horário solicitado já passou" : "Aguardando confirmação",
    };
    public async Task OnGetAsync(CancellationToken ct) => await LoadAsync(ct);
    public Task<IActionResult> OnPostConfirmAsync(Guid appointmentId, CancellationToken ct) => ChangeAsync(appointmentId, true, ct);
    public Task<IActionResult> OnPostCancelAsync(Guid appointmentId, CancellationToken ct) => ChangeAsync(appointmentId, false, ct);

    private async Task<IActionResult> ChangeAsync(Guid id, bool confirm, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new DomainValidationException("Confira o agendamento selecionado.");
            if (confirm) await appointments.ConfirmAsync(CurrentUser.TeamMemberId(User), id, ct);
            else await appointments.CancelOfficeAsync(CurrentUser.TeamMemberId(User), id, ct);
            TempData["Notice"] = confirm ? "Atendimento confirmado na sua agenda." : "Agendamento cancelado.";
            return RedirectToPage();
        }
        catch (DomainException exception) when (exception is DomainValidationException or DomainConflictException)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(ct);
            return Page();
        }
    }

    public Task<IActionResult> OnPostAdmitAsync(Guid appointmentId, CancellationToken ct) => ReceptionAsync(appointmentId, false, ct);
    public Task<IActionResult> OnPostFinishAsync(Guid appointmentId, CancellationToken ct) => ReceptionAsync(appointmentId, true, ct);

    private async Task<IActionResult> ReceptionAsync(Guid id, bool finish, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new DomainValidationException("Confira o agendamento selecionado.");
            if (finish) await reception.FinishAsync(ActorId, id, ct);
            else await reception.AdmitAsync(ActorId, id, ct);
            TempData["Notice"] = finish ? "Atendimento encerrado." : "Cliente admitido. A sala de atendimento está disponível na agenda.";
            return RedirectToPage();
        }
        catch (DomainValidationException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(ct);
            return Page();
        }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        Overview = await appointments.ReadOfficeAsync(CurrentUser.TeamMemberId(User), ct);
        if (CanChange) MyInvitations = await participants.ReadMineOfficeAsync(CurrentUser.TeamMemberId(User), ct);
    }
}


