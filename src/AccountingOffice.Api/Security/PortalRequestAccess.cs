using System.Security.Claims;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Api.Security;

public sealed class PortalRequestAccess(IOfficeRepository offices)
{
    public async Task RequireAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var office = await offices.GetAsync(CurrentUser.OfficeId(user), cancellationToken)
            ?? throw new DomainNotFoundException("Escritório não encontrado.");
        if (!office.IsActive || !office.PortalRequestsEnabled)
        {
            throw new DomainAuthorizationException("A área de solicitações está desativada no portal deste escritório.");
        }
    }
}
