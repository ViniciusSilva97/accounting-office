using System.Security.Claims;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Offices;
using AccountingOffice.Domain.ServiceRequests;

namespace AccountingOffice.Api.Security;

public sealed class PortalFileAccess(IOfficeRepository offices)
{
    public async Task<bool> CanReadAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var office = await LoadOfficeAsync(user, cancellationToken);
        return office.IsActive && office.PortalDocumentsEnabled;
    }

    public async Task<bool> CanUploadAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var office = await LoadOfficeAsync(user, cancellationToken);
        return office.IsActive && office.PortalDocumentsEnabled && office.PortalFileUploadEnabled;
    }

    public async Task RequireReadingAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (!await CanReadAsync(user, cancellationToken))
        {
            throw new DomainAuthorizationException("A área de documentos está desativada no portal deste escritório.");
        }
    }

    public async Task RequireUploadAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (!await CanUploadAsync(user, cancellationToken))
        {
            throw new DomainAuthorizationException("O envio de novos arquivos pelo portal está desativado neste escritório.");
        }
    }

    internal static ServiceRequestSnapshot WithoutDocumentMetadata(ServiceRequestSnapshot request) => request with
    {
        DocumentLinks = [],
        Activities = request.Activities.Where(activity =>
            activity.RelatedDocumentId is null
            && activity.Type is not (ServiceRequestActivityType.DocumentLinked or ServiceRequestActivityType.DocumentUnlinked))
            .ToArray(),
    };

    private async Task<Office> LoadOfficeAsync(ClaimsPrincipal user, CancellationToken cancellationToken) =>
        await offices.GetAsync(CurrentUser.OfficeId(user), cancellationToken)
        ?? throw new DomainNotFoundException("Escritório não encontrado.");
}
