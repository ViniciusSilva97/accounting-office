using System.ComponentModel.DataAnnotations;
using System.Text;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;

namespace AccountingOffice.Api.Pages.Team;

[Authorize(Policy = "OfficeMember")]
[Authorize(Roles = nameof(TeamRole.Admin))]
public sealed class IndexModel(IOfficeTeamAdministration team) : PageModel
{
    [BindProperty]
    public MemberInput Input { get; set; } = new();
    public OfficeTeamSummary Summary { get; private set; } = new([], []);
    public string? ActivationUrl { get; private set; }
    public bool ShowCreate { get; private set; }
    private Guid? SelectedMemberId { get; set; }
    public TeamMemberSummary? SelectedMember =>
        Summary.Members.FirstOrDefault(member => member.Id == SelectedMemberId) ?? Summary.Members.FirstOrDefault();

    public async Task OnGetAsync(Guid? membro, bool novo, CancellationToken cancellationToken)
    {
        SelectedMemberId = membro;
        ShowCreate = novo;
        await LoadAsync(cancellationToken);
    }

    public async Task<IActionResult> OnPostCreateAsync(Guid? membro, CancellationToken cancellationToken)
    {
        SelectedMemberId = membro;
        ShowCreate = true;
        await LoadAsync(cancellationToken);
        if (!ModelState.IsValid) return Page();
        try
        {
            var activation = await team.CreateAsync(CurrentUser.TeamMemberId(User),
                Input.FullName, Input.Email, Input.Role, cancellationToken);
            ShowActivation(activation);
            SelectedMemberId = activation.MemberId;
            ShowCreate = false;
            ModelState.Clear();
            Input = new();
            await LoadAsync(cancellationToken);
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostReissueAsync(Guid memberId,
        CancellationToken cancellationToken)
    {
        SelectedMemberId = memberId;
        await LoadAsync(cancellationToken);
        ModelState.Clear();
        try
        {
            ShowActivation(await team.ReissueAsync(CurrentUser.TeamMemberId(User),
                memberId, cancellationToken));
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAssignAsync(Guid memberId, Guid clientId,
        CancellationToken cancellationToken)
    {
        SelectedMemberId = memberId;
        await LoadAsync(cancellationToken);
        ModelState.Clear();
        try
        {
            await team.AssignAsync(CurrentUser.TeamMemberId(User), memberId, clientId, cancellationToken);
            TempData["Notice"] = "Acesso ao cliente atribuído.";
            return RedirectToPage(null, null, new { membro = memberId }, "team-detail");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostAccessAsync(Guid memberId, TeamRole? role, bool? isActive,
        CancellationToken cancellationToken)
    {
        SelectedMemberId = memberId;
        await LoadAsync(cancellationToken);
        ModelState.Clear();
        if (!role.HasValue || !isActive.HasValue || !Enum.IsDefined(role.Value))
        {
            ModelState.AddModelError(string.Empty, "Informe perfil e situação válidos.");
            return Page();
        }
        try
        {
            await team.UpdateAccessAsync(CurrentUser.TeamMemberId(User), memberId,
                role.Value, isActive.Value, cancellationToken);
            TempData["Notice"] = "Acesso atualizado. O colaborador deve entrar novamente.";
            return RedirectToPage(null, null, new { membro = memberId }, "team-detail");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostRevokeAsync(Guid memberId, Guid clientId,
        CancellationToken cancellationToken)
    {
        SelectedMemberId = memberId;
        await LoadAsync(cancellationToken);
        ModelState.Clear();
        try
        {
            await team.RevokeAsync(CurrentUser.TeamMemberId(User), memberId, clientId, cancellationToken);
            TempData["Notice"] = "Atribuição removida e sessão do colaborador invalidada. Histórico preservado.";
            return RedirectToPage(null, null, new { membro = memberId }, "team-detail");
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return Page();
        }
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store, no-cache";
        Response.Headers.Pragma = "no-cache";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Summary = await team.ListAsync(CurrentUser.TeamMemberId(User), cancellationToken);
    }

    private void ShowActivation(TeamActivation activation)
    {
        ActivationUrl = Url.Page("/Account/ResetPassword", pageHandler: null,
            values: new { email = activation.Email,
                code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(activation.Token)) },
            protocol: Request.Scheme);
    }

    public static string RoleLabel(TeamRole role) => role switch
    {
        TeamRole.Admin => "Administrador",
        TeamRole.Accountant => "Contador",
        TeamRole.Analyst => "Analista",
        TeamRole.Viewer => "Consulta",
        _ => "Perfil desconhecido",
    };

    public static string AccountStatus(TeamMemberSummary member) =>
        !member.IsActive ? "Inativo" : member.PendingActivation ? "Aguardando primeira senha" : "Conta ativa";

    public static string AccountStatusClass(TeamMemberSummary member) =>
        !member.IsActive ? "" : member.PendingActivation ? "onboarding" : "active";

    public sealed class MemberInput
    {
        [Required(ErrorMessage = "Informe o nome.")]
        [StringLength(180)]
        [Display(Name = "Nome")]
        public string FullName { get; set; } = "";
        [Required(ErrorMessage = "Informe o e-mail.")]
        [EmailAddress(ErrorMessage = "Informe um e-mail válido.")]
        [StringLength(254)]
        [Display(Name = "E-mail")]
        public string Email { get; set; } = "";
        [EnumDataType(typeof(TeamRole))]
        [Display(Name = "Perfil")]
        public TeamRole Role { get; set; } = TeamRole.Analyst;
    }
}
