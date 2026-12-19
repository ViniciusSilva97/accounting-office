using System.ComponentModel.DataAnnotations;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.ServiceRequests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FiscalIntakeModel(GetClientHandler getClient, OpenOfficeRequestHandler openRequest) : PageModel
{
    public ClientSnapshot Client { get; private set; } = null!;

    [BindProperty, Required(ErrorMessage = "Informe o assunto da solicitação.")]
    [StringLength(180, ErrorMessage = "Use até 180 caracteres para o assunto.")]
    public string Title { get; set; } = string.Empty;

    [BindProperty, Required(ErrorMessage = "Descreva o que o escritório precisa analisar.")]
    [StringLength(4000, ErrorMessage = "Use até 4.000 caracteres para a descrição.")]
    public string Description { get; set; } = string.Empty;

    [BindProperty, Required(ErrorMessage = "Informe o canal de recebimento.")]
    public OfficeIntakeChannel? Channel { get; set; }

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken cancellationToken)
    {
        if (User.IsInRole(TeamRole.Viewer.ToString()))
        {
            return Forbid();
        }

        Client = await getClient.HandleAsync(CurrentUser.TeamMemberId(User), id, cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken cancellationToken)
    {
        if (User.IsInRole(TeamRole.Viewer.ToString()))
        {
            return Forbid();
        }

        var actorId = CurrentUser.TeamMemberId(User);
        Client = await getClient.HandleAsync(actorId, id, cancellationToken);
        if (!ModelState.IsValid || Channel is not { } channel)
        {
            return Page();
        }

        try
        {
            var requestId = await openRequest.HandleAsync(
                new OpenOfficeFiscalRequestCommand(actorId, id, channel, Title, Description), cancellationToken);
            TempData[$"OfficeRequestNotice:{requestId}"] = "Solicitação fiscal aberta pelo escritório.";
            return RedirectToPage("/Clients/Requests", pageHandler: null, routeValues: new { id }, fragment: $"request-{requestId}");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return Page();
        }
    }
}
