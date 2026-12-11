using AccountingOffice.Application.Offices;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Team;

[Authorize(Policy = "OfficeMember")]
[Authorize(Roles = nameof(TeamRole.Admin))]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PortalRequestsModel(IOfficePortalRequestSettings settings) : PageModel
{
    [BindProperty]
    public bool? OpeningEnabled { get; set; }

    [BindProperty]
    public bool? RequestsEnabled { get; set; }

    [BindProperty]
    public bool? FileUploadEnabled { get; set; }

    [BindProperty]
    public bool? DocumentsEnabled { get; set; }

    [BindProperty]
    public bool? ConversationsEnabled { get; set; }

    [BindProperty]
    public bool? MeetingsEnabled { get; set; }

    [BindProperty]
    public OfficePortalProfile? Profile { get; set; }

    [BindProperty]
    public string? ExpectedSettings { get; set; }

    public OfficePortalSettingsSnapshot CurrentSettings { get; private set; } = null!;
    public OfficePortalSettingsHistory History { get; private set; } = new(TimeZoneInfo.Utc, []);
    public OfficePortalSettingsSnapshot? PreviewSettings { get; private set; }
    public OfficePortalProfile? CurrentProfile => OfficePortalProfiles.Match(CurrentSettings);

    public static string ProfileLabel(OfficePortalProfile? profile) => profile switch
    {
        OfficePortalProfile.Online => "Atendimento online",
        OfficePortalProfile.DocumentConsultation => "Consulta de documentos",
        OfficePortalProfile.Internal => "Operação interna",
        _ => "Personalizado",
    };

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        var actorId = CurrentUser.TeamMemberId(User);
        var snapshot = await settings.ReadAsync(actorId, cancellationToken);
        History = await settings.ReadRecentHistoryAsync(actorId, cancellationToken);
        CurrentSettings = snapshot;
        OpeningEnabled = snapshot.RequestOpeningEnabled;
        RequestsEnabled = snapshot.RequestsEnabled;
        FileUploadEnabled = snapshot.FileUploadEnabled;
        DocumentsEnabled = snapshot.DocumentsEnabled;
        ConversationsEnabled = snapshot.ConversationsEnabled;
        MeetingsEnabled = snapshot.MeetingsEnabled;
    }

    public async Task<IActionResult> OnPostPreviewProfileAsync(CancellationToken cancellationToken)
    {
        await OnGetAsync(cancellationToken);
        if (ModelState.IsValid && Profile is { } profile && Enum.IsDefined(profile))
        {
            PreviewSettings = OfficePortalProfiles.SettingsFor(profile);
        }
        else
        {
            ModelState.AddModelError(nameof(Profile), "Escolha um perfil válido.");
        }

        return Page();
    }

    public async Task<IActionResult> OnPostProfileAsync(CancellationToken cancellationToken)
    {
        var expectedSettings = ExpectedSettings;
        if (!ModelState.IsValid || Profile is not { } profile || !Enum.IsDefined(profile)
            || string.IsNullOrWhiteSpace(expectedSettings))
        {
            ModelState.AddModelError(nameof(Profile), "Confira a prévia antes de aplicar o perfil.");
            await OnGetAsync(cancellationToken);
            return Page();
        }

        try
        {
            await settings.ApplyProfileAsync(CurrentUser.TeamMemberId(User), profile, expectedSettings, cancellationToken);
            TempData["Notice"] = "Perfil do portal aplicado.";
            return RedirectToPage();
        }
        catch (DomainConflictException exception)
        {
            ModelState.AddModelError(nameof(Profile), exception.Message);
            await OnGetAsync(cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || OpeningEnabled is not { } enabled)
        {
            ModelState.AddModelError(nameof(OpeningEnabled), "Escolha uma opção para novas solicitações.");
            await OnGetAsync(cancellationToken);
            return Page();
        }

        await settings.SetOpeningAsync(CurrentUser.TeamMemberId(User), enabled, cancellationToken);
        TempData["Notice"] = "Configuração de solicitações salva.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRequestsAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || RequestsEnabled is not { } enabled)
        {
            ModelState.AddModelError(nameof(RequestsEnabled), "Escolha uma opção para a área de solicitações.");
            await OnGetAsync(cancellationToken);
            return Page();
        }

        await settings.SetRequestsAsync(CurrentUser.TeamMemberId(User), enabled, cancellationToken);
        TempData["Notice"] = "Configuração da área de solicitações salva.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostFileUploadAsync(CancellationToken cancellationToken)
    {
        var actorId = CurrentUser.TeamMemberId(User);
        if (!ModelState.IsValid || FileUploadEnabled is not { } enabled)
        {
            ModelState.AddModelError(nameof(FileUploadEnabled), "Escolha uma opção para o envio de arquivos.");
            await OnGetAsync(cancellationToken);
            return Page();
        }

        await settings.SetFileUploadAsync(actorId, enabled, cancellationToken);
        TempData["Notice"] = "Configuração de envio de arquivos salva.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDocumentsAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || DocumentsEnabled is not { } enabled)
        {
            ModelState.AddModelError(nameof(DocumentsEnabled), "Escolha uma opção para a área de documentos.");
            await OnGetAsync(cancellationToken);
            return Page();
        }

        await settings.SetDocumentsAsync(CurrentUser.TeamMemberId(User), enabled, cancellationToken);
        TempData["Notice"] = "Configuração da área de documentos salva.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostConversationsAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || ConversationsEnabled is not { } enabled)
        {
            ModelState.AddModelError(nameof(ConversationsEnabled), "Escolha uma opção para as conversas.");
            await OnGetAsync(cancellationToken);
            return Page();
        }

        await settings.SetConversationsAsync(CurrentUser.TeamMemberId(User), enabled, cancellationToken);
        TempData["Notice"] = "Configuração de conversas salva.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostMeetingsAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || MeetingsEnabled is not { } enabled)
        {
            ModelState.AddModelError(nameof(MeetingsEnabled), "Escolha uma opção para as reuniões.");
            await OnGetAsync(cancellationToken);
            return Page();
        }

        await settings.SetMeetingsAsync(CurrentUser.TeamMemberId(User), enabled, cancellationToken);
        TempData["Notice"] = "Configuração de reuniões salva.";
        return RedirectToPage();
    }
}
