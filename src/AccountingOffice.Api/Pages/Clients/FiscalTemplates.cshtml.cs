using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[Authorize(Roles = nameof(TeamRole.Admin))]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FiscalTemplatesModel(IFiscalTemplateCatalog catalog) : PageModel
{
    public FiscalTemplateCatalogPage Catalog { get; private set; } = new(1, false, []);
    public async Task OnGetAsync(int pagina = 1, CancellationToken ct = default) =>
        Catalog = await catalog.ListAsync(CurrentUser.TeamMemberId(User), pagina, ct);
}
