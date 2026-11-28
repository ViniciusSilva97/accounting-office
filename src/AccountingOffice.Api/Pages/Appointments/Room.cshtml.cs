using AccountingOffice.Api.Appointments;
using AccountingOffice.Api.Realtime;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Application.Offices;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Appointments;

[Authorize(Policy = "AppointmentRoom")]
public sealed class RoomModel(AppointmentRoomReader reader, LiveMessageService messages,
    IAppointmentRoomAccess access, IAppointmentReceptionService reception, IAppointmentVideoMediaAdapter video, Microsoft.Extensions.Options.IOptions<AccountingOffice.Infrastructure.Recordings.RecordingCaptureOptions> recording) : PageModel
{
    public AppointmentRoomSnapshot Room { get; private set; } = null!;
    public bool IsPortal => User.HasClaim(AccountingClaimTypes.UserKind, ApplicationUserKind.ClientContact.ToString());
    public string AgendaPage => IsPortal ? "/Portal/Appointments" : "/Appointments/Index";
    public string? AgendaPeriod => IsPortal ? null
        : AppointmentPresentation.AgendaPeriod(Request.Query["periodo"].ToString());
    public Guid RequestId { get; private set; }
    public bool VideoEnabled => video.Enabled && Room.Context.CanUseVideo;
    public bool RecordingEnabled => recording.Value.Enabled && VideoEnabled;
    public bool GroupVideoEnabled => video.GroupEnabled;
    public bool LocalVideoTesting => video.LocalTesting;
    public string LocalTime(DateTimeOffset instant) => OfficeTimeZoneResolver.Format(instant, Room.Context.TimeZone);

    public async Task OnGetAsync(Guid appointmentId, CancellationToken ct)
    {
        await LoadAsync(appointmentId, ct);
        RequestId = Guid.NewGuid();
    }

    public async Task<IActionResult> OnPostMessageAsync(Guid appointmentId, Guid requestId, string message, CancellationToken ct)
    {
        await LoadAsync(appointmentId, ct);
        RequestId = requestId;
        try
        {
            if (!ModelState.IsValid) throw new DomainValidationException("Confira a mensagem antes de enviar.");
            await messages.SendAsync(User, new(requestId, Room.Context.ClientId, Room.Context.ConversationId,
                message, appointmentId), ct);
            return RedirectToPage(new { appointmentId, periodo = AgendaPeriod });
        }
        catch (DomainException exception) when (exception is DomainValidationException or DomainConflictException)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return Page();
        }
    }

    public async Task<IActionResult> OnGetDownloadAsync(Guid appointmentId, Guid documentId, Guid versionId, CancellationToken ct)
    {
        var download = IsPortal
            ? await reader.DownloadPortalAsync(CurrentUser.ClientId(User), CurrentUser.ClientContactId(User),
                appointmentId, documentId, versionId, ct)
            : await reader.DownloadOfficeAsync(CurrentUser.TeamMemberId(User), appointmentId, documentId, versionId, ct);
        return File(download.Content, download.ContentType, download.FileName);
    }

    public async Task<IActionResult> OnPostFinishAsync(Guid appointmentId, CancellationToken ct)
    {
        await access.RequireOfficeAsync(CurrentUser.TeamMemberId(User), appointmentId, ct);
        await reception.FinishAsync(CurrentUser.TeamMemberId(User), appointmentId, ct);
        TempData["Notice"] = "Atendimento encerrado. A conversa e os documentos continuam nas suas áreas habituais.";
        return RedirectToPage("/Appointments/Index", new { periodo = AgendaPeriod });
    }

    private async Task LoadAsync(Guid appointmentId, CancellationToken ct) => Room = IsPortal
        ? await reader.ReadPortalAsync(CurrentUser.ClientId(User), CurrentUser.ClientContactId(User), appointmentId, ct)
        : await reader.ReadOfficeAsync(CurrentUser.TeamMemberId(User), appointmentId, ct);
}


