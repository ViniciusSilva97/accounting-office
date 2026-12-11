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

    public static Guid OfficeId(ClaimsPrincipal principal) =>
        RequiredGuidClaim(
            principal,
            AccountingClaimTypes.OfficeId,
            "A identidade autenticada não está vinculada a um escritório.");

    public static Guid ClientId(ClaimsPrincipal principal) =>
        RequiredGuidClaim(
            principal,
            AccountingClaimTypes.ClientId,
            "A identidade autenticada não está vinculada a um cliente.");

    public static Guid ClientContactId(ClaimsPrincipal principal) =>
        RequiredGuidClaim(
            principal,
            AccountingClaimTypes.ClientContactId,
            "A identidade autenticada não está vinculada a um contato.");

    private static Guid RequiredGuidClaim(
        ClaimsPrincipal principal,
        string claimType,
        string message)
    {
        var value = principal.FindFirstValue(claimType);
        return Guid.TryParse(value, out var id)
            ? id
            : throw new DomainAuthorizationException(message);
    }
}
