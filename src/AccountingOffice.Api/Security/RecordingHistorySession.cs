using System.Security.Claims;
using AccountingOffice.Infrastructure.Identity;

namespace AccountingOffice.Api.Security;

public sealed class RecordingHistorySession(MessageReadSession sessions)
{
    public async Task<Guid> UserIdAsync(ClaimsPrincipal principal) =>
        principal.HasClaim(AccountingClaimTypes.UserKind, ApplicationUserKind.ClientContact.ToString())
            ? (await sessions.PortalAsync(principal)).UserId : (await sessions.OfficeAsync(principal)).UserId;
}
