using AccountingOffice.Application.Appointments;
using AccountingOffice.Application.Offices;
using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Appointments;

[Authorize(Policy = "AppointmentRoom")]
public sealed class ParticipantsModel(IAppointmentParticipantService participants, IAppointmentVideoMediaAdapter video) : PageModel
{
    public bool GroupVideoEnabled => video.GroupEnabled;
    public AppointmentParticipantOverview Overview { get; private set; } = null!;
    public Guid AppointmentId { get; private set; }
    public Guid OperationId { get; private set; }
    public bool IsPortal => User.HasClaim(AccountingClaimTypes.UserKind, ApplicationUserKind.ClientContact.ToString());
    public string AgendaPage => IsPortal ? "/Portal/Appointments" : "/Appointments/Index";
    public string LocalTime(DateTimeOffset value) => OfficeTimeZoneResolver.Format(value, Overview.TimeZone);
    public string StatusLabel(AppointmentGuestRow row) => row.RevokedAt.HasValue ? "Revogado"
        : row.AdmittedAt.HasValue ? "Admitido" : row.AcceptedAt.HasValue ? "Aceito · aguardando admissão" : "Aguardando aceite";
    public bool CanEnter(AppointmentGuestRow row) => Overview.CanAdmit && row.AdmittedAt.HasValue && row.RevokedAt is null;

    public Task OnGetAsync(Guid appointmentId, CancellationToken ct) => LoadAsync(appointmentId, ct);

    public Task<IActionResult> OnPostInviteContactAsync(Guid appointmentId, Guid operationId, Guid guestId, CancellationToken ct) =>
        ChangeAsync(appointmentId, () => InviteAsync(appointmentId, operationId, AppointmentActorKind.ClientContact, guestId, ct), "Convite registrado.", ct);
    public Task<IActionResult> OnPostInviteMemberAsync(Guid appointmentId, Guid operationId, Guid guestId, CancellationToken ct) =>
        ChangeAsync(appointmentId, () => InviteAsync(appointmentId, operationId, AppointmentActorKind.OfficeMember, guestId, ct), "Convite registrado.", ct);

    public Task<IActionResult> OnPostAcceptAsync(Guid appointmentId, Guid invitationId, CancellationToken ct) =>
        ChangeAsync(appointmentId, () => IsPortal
            ? participants.AcceptPortalAsync(CurrentUser.ClientId(User), CurrentUser.ClientContactId(User), appointmentId, invitationId, ct)
            : participants.AcceptOfficeAsync(CurrentUser.TeamMemberId(User), appointmentId, invitationId, ct), "Convite aceito. Aguarde sua admissão.", ct);

    public Task<IActionResult> OnPostAdmitAsync(Guid appointmentId, Guid invitationId, CancellationToken ct) =>
        ChangeAsync(appointmentId, () => HostChangeAsync(appointmentId, invitationId, true, ct), "Convidado admitido na sala.", ct);
    public Task<IActionResult> OnPostRevokeAsync(Guid appointmentId, Guid invitationId, CancellationToken ct) =>
        ChangeAsync(appointmentId, () => HostChangeAsync(appointmentId, invitationId, false, ct), "Convite revogado. O acesso à sala foi retirado.", ct);

    private Task InviteAsync(Guid id, Guid operation, AppointmentActorKind kind, Guid guest, CancellationToken ct)
    {
        if (IsPortal) throw new DomainAuthorizationException("Somente o responsável pode convidar.");
        return participants.InviteAsync(CurrentUser.TeamMemberId(User), id, operation, kind, guest, ct);
    }

    private Task HostChangeAsync(Guid id, Guid invitation, bool admit, CancellationToken ct)
    {
        if (IsPortal) throw new DomainAuthorizationException("Somente o responsável pode admitir ou revogar.");
        return admit ? participants.AdmitGuestAsync(CurrentUser.TeamMemberId(User), id, invitation, ct)
            : participants.RevokeGuestAsync(CurrentUser.TeamMemberId(User), id, invitation, ct);
    }

    private async Task<IActionResult> ChangeAsync(Guid id, Func<Task> change, string notice, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new DomainValidationException("Confira o participante selecionado.");
            await change();
            TempData["Notice"] = notice;
            return RedirectToPage(new { appointmentId = id });
        }
        catch (DomainException exception) when (exception is DomainValidationException or DomainConflictException)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, ct);
            return Page();
        }
    }

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        AppointmentId = id; OperationId = Guid.NewGuid();
        Overview = IsPortal
            ? await participants.ReadPortalAsync(CurrentUser.ClientId(User), CurrentUser.ClientContactId(User), id, ct)
            : await participants.ReadOfficeAsync(CurrentUser.TeamMemberId(User), id, ct);
    }
}
