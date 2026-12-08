using System.Security.Claims;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Api.Security;

public sealed class PortalConversationAccess(IOfficeRepository offices)
{
    public async Task<bool> IsEnabledAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var office = await offices.GetAsync(CurrentUser.OfficeId(user), cancellationToken)
            ?? throw new DomainNotFoundException("Escritório não encontrado.");
        return office.IsActive && office.PortalConversationsEnabled;
    }

    public async Task RequireAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (!await IsEnabledAsync(user, cancellationToken))
        {
            throw new DomainAuthorizationException("As conversas estão desativadas no portal deste escritório.");
        }
    }
}
