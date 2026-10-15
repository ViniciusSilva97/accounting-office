using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Infrastructure.Identity;

public sealed class AccountingClaimsPrincipalFactory(
    UserManager<ApplicationUser> userManager,
    IOptions<IdentityOptions> optionsAccessor)
    : UserClaimsPrincipalFactory<ApplicationUser>(userManager, optionsAccessor)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim(AccountingClaimTypes.TeamMemberId, user.TeamMemberId.ToString()));
        identity.AddClaim(new Claim(AccountingClaimTypes.OfficeId, user.OfficeId.ToString()));
        identity.AddClaim(new Claim(AccountingClaimTypes.FullName, user.FullName));
        identity.AddClaim(new Claim(ClaimTypes.Role, user.Role.ToString()));
        return identity;
    }
}
