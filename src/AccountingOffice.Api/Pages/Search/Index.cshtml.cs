using AccountingOffice.Application.Search;
using AccountingOffice.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Search;

[Authorize(Policy = "OfficeMember")]
public sealed class IndexModel(SearchGlobalHandler search) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "q")]
    public string? Term { get; set; }

    [BindProperty(SupportsGet = true, Name = "type")]
    public SearchEntityType? EntityType { get; set; }

    [BindProperty(SupportsGet = true, Name = "page")]
    public int PageNumber { get; set; } = 1;

    public GlobalSearchPage Results { get; private set; } =
        new([], 0, 1, 20, true, null);

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        try
        {
            Results = await search.HandleAsync(
                CurrentUser.TeamMemberId(User),
                new GlobalSearchQuery(Term, EntityType, PageNumber),
                cancellationToken);
        }
        catch (DomainValidationException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            Results = new GlobalSearchPage([], 0, Math.Max(1, PageNumber), 20, true, null);
        }
    }

    public string EntityTypeLabel(SearchEntityType entityType) => entityType switch
    {
        SearchEntityType.Client => "Cliente",
        SearchEntityType.ServiceRequest => "Solicitação",
        SearchEntityType.ClientDocument => "Documento",
        SearchEntityType.BusinessFile => "Arquivo empresarial",
        _ => entityType.ToString(),
    };
}
