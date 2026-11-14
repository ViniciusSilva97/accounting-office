using System.Security.Claims;
using AccountingOffice.Application.Support;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;

namespace AccountingOffice.Api.Security;

public sealed class MessageReadSession(SignInManager<ApplicationUser> signIn)
{
    public async Task<OfficeMessageReadActor> OfficeAsync(ClaimsPrincipal principal)
    {
        var user = await signIn.ValidateSecurityStampAsync(principal)
            ?? throw new DomainAuthorizationException("Sessão encerrada.");
        if (user.UserKind != ApplicationUserKind.OfficeMember || user.TeamMemberId is null
            || user.Role is null || user.TeamMemberId != CurrentUser.TeamMemberId(principal))
            throw new DomainAuthorizationException("Acesso indisponível.");
        return new(user.Id, user.OfficeId, user.TeamMemberId.Value, user.Role.Value);
    }

    public async Task<PortalMessageReadActor> PortalAsync(ClaimsPrincipal principal)
    {
        var user = await signIn.ValidateSecurityStampAsync(principal)
            ?? throw new DomainAuthorizationException("Sessão encerrada.");
        if (user.UserKind != ApplicationUserKind.ClientContact || !user.PortalAccessEnabled
            || user.ClientId is null || user.ClientContactId is null
            || !principal.HasClaim(AccountingClaimTypes.PortalAccessEnabled, "true")
            || user.ClientId != CurrentUser.ClientId(principal)
            || user.ClientContactId != CurrentUser.ClientContactId(principal))
            throw new DomainAuthorizationException("Acesso indisponível.");
        return new(user.Id, user.OfficeId, user.ClientId.Value, user.ClientContactId.Value);
    }
}
