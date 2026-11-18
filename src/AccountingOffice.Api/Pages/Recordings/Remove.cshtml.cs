using AccountingOffice.Api.Security;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Recordings;

[Authorize(Policy = "OfficeMember")]
public sealed class RemoveModel(IRecordingHistoryService history, IRecordingRetentionService retention,
    RecordingHistorySession sessions) : PageModel
{
    public RecordingHistoryRow Recording { get; private set; } = null!;
    public async Task OnGetAsync(Guid recordingId, CancellationToken ct)
    {
        Recording = await history.ReadOneAsync(await sessions.UserIdAsync(User), recordingId, ct);
        if (!Recording.CanRemove) throw new DomainAuthorizationException("A remoção não está disponível para esta gravação ou para seu acesso.");
    }
    public async Task<IActionResult> OnPostAsync(Guid recordingId, bool confirmed, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new DomainValidationException("Confira a confirmação de remoção.");
            await retention.RequestRemovalAsync(await sessions.UserIdAsync(User), recordingId, confirmed, ct);
            TempData["Notice"] = "Remoção solicitada. O acesso foi bloqueado; a limpeza e a liberação de espaço ocorrerão quando os arquivos não estiverem em uso.";
            return RedirectToPage("/Recordings/Index");
        }
        catch (DomainException exception) when (exception is DomainValidationException or DomainConflictException)
        {
            ModelState.AddModelError(string.Empty, exception.Message); await OnGetAsync(recordingId, ct); return Page();
        }
    }
}
