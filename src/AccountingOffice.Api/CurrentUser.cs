using System.Security.Claims;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure.Identity;

namespace AccountingOffice.Api;

public static class CurrentUser
{
    public static Guid TeamMemberId(ClaimsPrincipal principal)
    {
        var value = principal.FindFirstValue(AccountingClaimTypes.TeamMemberId);
        return Guid.TryParse(value, out var id)
            ? id
            : throw new DomainAuthorizationException(
                "A identidade autenticada não está vinculada à equipe.");
    }
}
