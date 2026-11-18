using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Application.Offices;
using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Portal;

[Authorize(Policy = "ClientPortal")]
public sealed class AppointmentsModel(IAppointmentService appointments, IAppointmentReceptionService reception, IApplicationClock clock,
    IAppointmentParticipantService participants,
    Microsoft.Extensions.Options.IOptions<AccountingOffice.Infrastructure.Recordings.RecordingCaptureOptions> recordings) : PageModel
{
    public bool HistoryEnabled => recordings.Value.HistoryEnabled;
    [BindProperty] public AppointmentInput Input { get; set; } = new();
    public IReadOnlyList<AppointmentGuestInvitation> MyInvitations { get; private set; } = [];
    public AppointmentOverview Overview { get; private set; } = new(TimeZoneInfo.Utc, [], []);
    public Guid ContactId => CurrentUser.ClientContactId(User);
    public DateTimeOffset Now => clock.UtcNow;
    public string LocalTime(DateTimeOffset instant) => OfficeTimeZoneResolver.Format(instant, Overview.TimeZone);
    public string StatusLabel(AppointmentRow row) => row.Status switch
    {
        AppointmentStatus.Confirmed => "Confirmado",
        AppointmentStatus.Cancelled => "Cancelado",
        _ => row.StartsAt <= Now ? "Horário solicitado já passou" : "Aguardando confirmação do escritório",
    };

    public async Task OnGetAsync(Guid? conversationId, CancellationToken ct)
    {
        Input.OperationId = Guid.NewGuid();
        await LoadAsync(ct);
        if (conversationId is { } id && Overview.Conversations.Any(row => row.Id == id)) Input.ConversationId = id;
    }

    public async Task<IActionResult> OnPostRequestAsync(CancellationToken ct)
    {
        await LoadAsync(ct);
        if (!ModelState.IsValid) return Page();
        try
        {
            await appointments.RequestAsync(CurrentUser.ClientId(User), ContactId, Input.OperationId,
                Input.ConversationId, AppointmentTime.ParseLocal(Input.LocalStart, Overview.TimeZone), ct);
            TempData["Notice"] = "Horário solicitado. Aguarde a confirmação do escritório.";
            return RedirectToPage();
        }
        catch (DomainException exception) when (exception is DomainValidationException or DomainConflictException)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostCancelAsync(Guid appointmentId, CancellationToken ct)
    {
        try
        {
            await appointments.CancelPortalAsync(CurrentUser.ClientId(User), ContactId, appointmentId, ct);
            TempData["Notice"] = "Agendamento cancelado. Você pode solicitar outro horário.";
            return RedirectToPage();
        }
        catch (DomainValidationException exception)
        {
            Input.OperationId = Guid.NewGuid();
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(ct);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostArriveAsync(Guid appointmentId, CancellationToken ct)
    {
        try
        {
            await reception.ArriveAsync(CurrentUser.ClientId(User), ContactId, appointmentId, ct);
            TempData["Notice"] = "Chegada registrada. Acompanhe abaixo a situação da recepção.";
            return RedirectToPage();
        }
        catch (DomainValidationException exception)
        {
            Input.OperationId = Guid.NewGuid();
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(ct);
            return Page();
        }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        Overview = await appointments.ReadPortalAsync(CurrentUser.ClientId(User), ContactId, ct);
        MyInvitations = await participants.ReadMinePortalAsync(CurrentUser.ClientId(User), ContactId, ct);
    }

    public sealed class AppointmentInput
    {
        public Guid OperationId { get; set; }
        public Guid ConversationId { get; set; }
        public string LocalStart { get; set; } = "";
    }
}

