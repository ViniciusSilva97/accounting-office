using System.Security.Claims;
using AccountingOffice.Domain.Identity;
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
        identity.AddClaim(new Claim(AccountingClaimTypes.OfficeId, user.OfficeId.ToString()));
        identity.AddClaim(new Claim(AccountingClaimTypes.FullName, user.FullName));
        identity.AddClaim(new Claim(AccountingClaimTypes.UserKind, user.UserKind.ToString()));
        identity.AddClaim(
            new Claim(
                AccountingClaimTypes.PortalAccessEnabled,
                user.PortalAccessEnabled ? "true" : "false"));

        if (user.TeamMemberId is Guid teamMemberId && user.Role is TeamRole role)
        {
            identity.AddClaim(
                new Claim(AccountingClaimTypes.TeamMemberId, teamMemberId.ToString()));
            identity.AddClaim(new Claim(ClaimTypes.Role, role.ToString()));
        }

        if (user.ClientId is Guid clientId && user.ClientContactId is Guid contactId)
        {
            identity.AddClaim(new Claim(AccountingClaimTypes.ClientId, clientId.ToString()));
            identity.AddClaim(
                new Claim(AccountingClaimTypes.ClientContactId, contactId.ToString()));
            identity.AddClaim(new Claim(ClaimTypes.Role, "Client"));
        }

        return identity;
    }
}

