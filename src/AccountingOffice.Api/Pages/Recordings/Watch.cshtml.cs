using AccountingOffice.Api.Security;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Recordings;

[Authorize]
public sealed class WatchModel(IRecordingHistoryService history, RecordingHistorySession sessions) : PageModel
{
    public RecordingHistoryRow Recording { get; private set; } = null!;
    public async Task OnGetAsync(Guid recordingId, CancellationToken ct)
    {
        Recording = await history.ReadOneAsync(await sessions.UserIdAsync(User), recordingId, ct);
        if (!Recording.CanWatch) throw new DomainAuthorizationException("A reprodução desta gravação não está disponível para seu acesso.");
    }
}
