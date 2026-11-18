using AccountingOffice.Api.Security;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Recordings;

[Authorize(Policy = "OfficeMember")]
public sealed class AccessModel(IRecordingHistoryService history, RecordingHistorySession sessions) : PageModel
{
    public RecordingAccessOverview Overview { get; private set; } = null!;
    public async Task OnGetAsync(Guid recordingId, CancellationToken ct) =>
        Overview = await history.ReadAccessAsync(await sessions.UserIdAsync(User), recordingId, ct);

    public async Task<IActionResult> OnPostAsync(Guid recordingId, Guid contactId, bool canWatch, bool canDownload, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new DomainValidationException("Confira o contato e as permissões.");
            await history.ChangeAccessAsync(await sessions.UserIdAsync(User), recordingId, contactId, canWatch, canDownload, ct);
            TempData["Notice"] = "Permissões da gravação atualizadas.";
            return RedirectToPage(new { recordingId });
        }
        catch (DomainException exception) when (exception is DomainValidationException or DomainConflictException)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await OnGetAsync(recordingId, ct); return Page();
        }
    }
}
