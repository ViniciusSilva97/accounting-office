using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Offices;
using AccountingOffice.Domain.BusinessFiles;
using AccountingOffice.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
public sealed class BusinessFileSearchModel(
    GetClientHandler getClient,
    SearchBusinessFilesHandler searchFiles,
    DownloadBusinessFileHandler downloadFile,
    OfficeTimeZoneResolver timeZoneResolver) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public string? SearchTerm { get; set; }

    [BindProperty(SupportsGet = true)]
    public BusinessFileStatus? StatusFilter { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? FormatFilter { get; set; }

    [BindProperty(SupportsGet = true)]
    public DateOnly? SentFrom { get; set; }

    [BindProperty(SupportsGet = true)]
    public DateOnly? SentTo { get; set; }

    [BindProperty(SupportsGet = true)]
    public int PageNumber { get; set; } = 1;

    public ClientSnapshot Client { get; private set; } = null!;
    public BusinessFileSearchPage Results { get; private set; } = new([], 0, 1, 20);
    public TimeZoneInfo OfficeTimeZone { get; private set; } = TimeZoneInfo.Utc;

    public async Task OnGetAsync(Guid id, CancellationToken cancellationToken)
    {
        var actorId = CurrentUser.TeamMemberId(User);
        Client = await getClient.HandleAsync(actorId, id, cancellationToken);
        OfficeTimeZone = await timeZoneResolver.ResolveForClientAsync(id, cancellationToken);

        try
        {
            Results = await searchFiles.HandleAsync(
                actorId,
                id,
                new SearchBusinessFilesQuery(
                    SearchTerm,
                    StatusFilter,
                    FormatFilter,
                    SentFrom,
                    SentTo,
                    PageNumber),
                cancellationToken);
        }
        catch (DomainValidationException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            Results = new BusinessFileSearchPage([], 0, Math.Max(1, PageNumber), 20);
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

    public string SizeLabel(long bytes) => bytes >= 1024 * 1024
        ? $"{bytes / 1024d / 1024d:N1} MB"
        : $"{Math.Max(1, bytes / 1024d):N0} KB";

    public string LocalDateTime(DateTimeOffset value) =>
        OfficeTimeZoneResolver.Format(value, OfficeTimeZone);
}
