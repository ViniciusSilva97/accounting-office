using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Application.Clients;
using AccountingOffice.Domain.BusinessFiles;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
public sealed class BusinessFilesModel(
    GetClientHandler getClient,
    ListBusinessFilesHandler listFiles,
    UploadBusinessFileHandler uploadFile,
    DownloadBusinessFileHandler downloadFile) : PageModel
{
    public ClientSnapshot Client { get; private set; } = null!;
    public IReadOnlyList<BusinessFileSnapshot> Files { get; private set; } = [];
    public bool CanChange => !User.IsInRole(TeamRole.Viewer.ToString());

    public async Task OnGetAsync(Guid id, CancellationToken cancellationToken) =>
        await LoadAsync(id, cancellationToken);

    public async Task<IActionResult> OnPostUploadAsync(
        Guid id,
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (file is null)
        {
            ModelState.AddModelError(string.Empty, "Selecione um arquivo para análise.");
            await LoadAsync(id, cancellationToken);
            return Page();
        }

        try
        {
            await using var content = file.OpenReadStream();
            var result = await uploadFile.HandleWithResultAsync(
                new UploadBusinessFileCommand(
                    CurrentUser.TeamMemberId(User),
                    id,
                    new BusinessFileUpload(content, file.FileName, file.ContentType)),
                cancellationToken);
            TempData["Notice"] = result.WasDuplicate
                ? "Este arquivo já havia sido enviado. O registro original foi mantido sem criar duplicidade."
                : result.File.Status switch
                {
                    BusinessFileStatus.Completed => "Arquivo recebido e analisado.",
                    BusinessFileStatus.Unsupported =>
                        "Arquivo preservado, mas o formato ainda não possui adaptador.",
                    BusinessFileStatus.Failed =>
                        "Arquivo preservado, porém a análise segura encontrou uma falha.",
                    _ => "Arquivo recebido para processamento.",
                };
            return RedirectToPage(new { id });
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            await LoadAsync(id, cancellationToken);
            return Page();
        }
    }

    public async Task<IActionResult> OnGetDownloadAsync(
        Guid id,
        Guid fileId,
        CancellationToken cancellationToken)
    {
        var download = await downloadFile.HandleAsync(
            CurrentUser.TeamMemberId(User),
            id,
            fileId,
            cancellationToken);
        return File(download.Content, download.ContentType, download.FileName);
    }

    public string StatusLabel(BusinessFileStatus status) => status switch
    {
        BusinessFileStatus.Received => "Recebido",
        BusinessFileStatus.Queued => "Na fila",
        BusinessFileStatus.Processing => "Em processamento",
        BusinessFileStatus.Completed => "Analisado",
        BusinessFileStatus.Unsupported => "Formato ainda não suportado",
        BusinessFileStatus.Failed => "Falha controlada",
        _ => status.ToString(),
    };

    public string SeverityLabel(BusinessFileFindingSeverity severity) => severity switch
    {
        BusinessFileFindingSeverity.Error => "Erro",
        BusinessFileFindingSeverity.Warning => "Aviso",
        BusinessFileFindingSeverity.Information => "Informação",
        BusinessFileFindingSeverity.Divergence => "Divergência",
        BusinessFileFindingSeverity.SuggestedCorrection => "Sugestão",
        _ => severity.ToString(),
    };

    public string SizeLabel(long bytes) => bytes >= 1024 * 1024
        ? $"{bytes / 1024d / 1024d:N1} MB"
        : $"{Math.Max(1, bytes / 1024d):N0} KB";

    private async Task LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        var actorId = CurrentUser.TeamMemberId(User);
        Client = await getClient.HandleAsync(actorId, id, cancellationToken);
        Files = await listFiles.HandleAsync(actorId, id, cancellationToken);
    }
}

