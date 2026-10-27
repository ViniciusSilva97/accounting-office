using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Application.Clients;
using AccountingOffice.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
public sealed class BusinessFilePreviewModel(
    GetClientHandler getClient,
    DownloadBusinessFileHandler downloadFile,
    BuildBusinessFilePreviewHandler buildPreview) : PageModel
{
    public ClientSnapshot Client { get; private set; } = null!;
    public BusinessFilePreview Preview { get; private set; } = null!;
    public string OriginalFileName { get; private set; } = string.Empty;

    public async Task<IActionResult> OnGetAsync(
        Guid id,
        Guid fileId,
        CancellationToken cancellationToken)
    {
        var actorId = CurrentUser.TeamMemberId(User);
        Client = await getClient.HandleAsync(actorId, id, cancellationToken);
        var download = await downloadFile.HandleAsync(
            actorId,
            id,
            fileId,
            cancellationToken);
        await using var content = download.Content;
        OriginalFileName = download.FileName;
        Preview = await buildPreview.HandleAsync(download, cancellationToken)
            ?? throw new DomainNotFoundException(
                "Este formato ainda não possui visualização amigável.");
        return Page();
    }
}

