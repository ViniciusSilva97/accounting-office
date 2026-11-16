using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Appointments;

[Authorize(Policy = "AppointmentRoom")]
public sealed class RecordingConsentModel(IAppointmentRecordingConsentService consents, Microsoft.Extensions.Options.IOptions<AccountingOffice.Infrastructure.Recordings.RecordingCaptureOptions> recording) : PageModel
{
    public bool CaptureEnabled => recording.Value.Enabled;
    public RecordingConsentOverview Overview { get; private set; } = null!;
    public Guid OperationId { get; private set; }
    private bool IsPortal => User.HasClaim(AccountingClaimTypes.UserKind, ApplicationUserKind.ClientContact.ToString());
    public Task OnGetAsync(Guid appointmentId, CancellationToken ct) => LoadAsync(appointmentId, ct);
    public Task<IActionResult> OnPostRequestAsync(Guid appointmentId, Guid operationId, CancellationToken ct) =>
        ChangeAsync(appointmentId, () => IsPortal ? throw new DomainAuthorizationException("Somente o responsável pode preparar a gravação.")
            : consents.RequestConsentAsync(CurrentUser.TeamMemberId(User), appointmentId, operationId, ct), ct);
    public Task<IActionResult> OnPostConfirmAsync(Guid appointmentId, Guid requestId, string policyVersion, bool acknowledged, CancellationToken ct) =>
        ChangeAsync(appointmentId, () => !acknowledged ? throw new DomainValidationException("Leia a proposta e marque a confirmação individual.")
            : IsPortal ? consents.ConfirmConsentPortalAsync(CurrentUser.ClientId(User), CurrentUser.ClientContactId(User), appointmentId, requestId, policyVersion, ct)
            : consents.ConfirmConsentOfficeAsync(CurrentUser.TeamMemberId(User), appointmentId, requestId, policyVersion, ct), ct);
    public Task<IActionResult> OnPostWithdrawAsync(Guid appointmentId, Guid requestId, CancellationToken ct) =>
        ChangeAsync(appointmentId, () => IsPortal
            ? consents.WithdrawConsentPortalAsync(CurrentUser.ClientId(User), CurrentUser.ClientContactId(User), appointmentId, requestId, ct)
            : consents.WithdrawConsentOfficeAsync(CurrentUser.TeamMemberId(User), appointmentId, requestId, ct), ct);

    private async Task<IActionResult> ChangeAsync(Guid id, Func<Task> change, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new DomainValidationException("Confira os dados da confirmação.");
            await change(); return RedirectToPage(new { appointmentId = id });
        }
        catch (DomainException exception) when (exception is DomainValidationException or DomainConflictException)
        {
            ModelState.AddModelError(string.Empty, exception.Message); await LoadAsync(id, ct); return Page();
        }
    }
    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        OperationId = Guid.NewGuid();
        Overview = IsPortal ? await consents.ReadConsentPortalAsync(CurrentUser.ClientId(User), CurrentUser.ClientContactId(User), id, ct)
            : await consents.ReadConsentOfficeAsync(CurrentUser.TeamMemberId(User), id, ct);
    }
}
