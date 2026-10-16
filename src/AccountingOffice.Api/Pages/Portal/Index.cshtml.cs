using AccountingOffice.Application.Clients;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Portal;

[Authorize(Policy = "ClientPortal")]
public sealed class IndexModel(GetPortalClientHandler getClient) : PageModel
{
    public PortalClientSnapshot Client { get; private set; } = null!;

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Client = await getClient.HandleAsync(
            CurrentUser.ClientId(User),
            CurrentUser.ClientContactId(User),
            cancellationToken);
    }
}
