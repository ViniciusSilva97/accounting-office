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
public sealed class AdmissionModel(GetClientHandler getClient, OpenOfficeAdmissionHandler openAdmission) : PageModel
{
    public ClientSnapshot Client { get; private set; } = null!;

    [BindProperty, Required(ErrorMessage = "Informe o nome do trabalhador.")]
    [StringLength(180, ErrorMessage = "Use até 180 caracteres para o nome.")]
    public string WorkerName { get; set; } = string.Empty;

    [BindProperty, Required(ErrorMessage = "Informe o cargo previsto.")]
    [StringLength(150, ErrorMessage = "Use até 150 caracteres para o cargo.")]
    public string JobTitle { get; set; } = string.Empty;

    [BindProperty, Required(ErrorMessage = "Informe a data prevista de início.")]
    public DateOnly? StartDate { get; set; }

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
        if (!ModelState.IsValid || StartDate is not { } date || Channel is not { } channel)
        {
            return Page();
        }

        try
        {
            var requestId = await openAdmission.HandleAsync(new OpenOfficeAdmissionCommand(
                actorId, id, channel, new AdmissionIntakeData(WorkerName, JobTitle, date)), cancellationToken);
            TempData[$"OfficeRequestNotice:{requestId}"] = "Admissão aberta pelo escritório.";
            return RedirectToPage("/Clients/Requests", pageHandler: null, routeValues: new { id, admissoes = "true" },
                fragment: $"request-{requestId}");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return Page();
        }
    }

    public static string ChannelLabel(OfficeIntakeChannel channel) => channel switch
    {
        OfficeIntakeChannel.Phone => "Telefone",
        OfficeIntakeChannel.InPerson => "Presencial",
        OfficeIntakeChannel.Message => "Mensagem",
        OfficeIntakeChannel.Email => "E-mail",
        _ => channel.ToString(),
    };
}
