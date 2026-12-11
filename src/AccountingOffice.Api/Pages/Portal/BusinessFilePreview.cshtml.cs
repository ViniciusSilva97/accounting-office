using AccountingOffice.Api.Security;
using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Portal;

[Authorize(Policy = "ClientPortal")]
public sealed class BusinessFilePreviewModel(
    DownloadBusinessFileHandler downloadFile,
    BuildBusinessFilePreviewHandler buildPreview,
    PortalFileAccess filesAccess) : PageModel
{
    public BusinessFilePreview Preview { get; private set; } = null!;
    public string OriginalFileName { get; private set; } = string.Empty;

    public async Task<IActionResult> OnGetAsync(
        Guid fileId,
        CancellationToken cancellationToken)
    {
        await filesAccess.RequireReadingAsync(User, cancellationToken);
        var download = await downloadFile.HandlePortalAsync(
            CurrentUser.ClientId(User),
            CurrentUser.ClientContactId(User),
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
