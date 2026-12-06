using AccountingOffice.Application.Clients;
using AccountingOffice.Application.ServiceRequests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PayrollModel(GetClientHandler getClient, IAdmissionEmploymentService admissionEmployment) : PageModel
{
    public ClientSnapshot Client { get; private set; } = null!;
    public AdmissionEmploymentWorkspace Workspace { get; private set; } = null!;

    public async Task OnGetAsync(Guid id, CancellationToken cancellationToken)
    {
        var actorId = CurrentUser.TeamMemberId(User);
        Client = await getClient.HandleAsync(actorId, id, cancellationToken);
        Workspace = await admissionEmployment.ReadAsync(actorId, id, cancellationToken);
    }
}
