namespace AccountingOffice.Application.BusinessFiles;

public sealed class BuildBusinessFilePreviewHandler(
    BusinessFilePreviewBuilderCatalog catalog)
{
    private const int ProbeLength = 128 * 1024;

    public async Task<BusinessFilePreview?> HandleAsync(
        BusinessFileDownload download,
        CancellationToken cancellationToken)
    {
        await using var buffer = new MemoryStream();
        await download.Content.CopyToAsync(buffer, cancellationToken);
        var bytes = buffer.ToArray();
        var prefixLength = Math.Min(bytes.Length, ProbeLength);
        var probe = new BusinessFileProbe(
            download.FileName,
            download.ContentType,
            bytes.LongLength,
            bytes.AsMemory(0, prefixLength));
        var builder = catalog.Resolve(probe);
        if (builder is null)
        {
            return null;
        }

        await using var content = new MemoryStream(bytes, writable: false);
        return await builder.BuildAsync(
            new BusinessFilePreviewInput(
                download.FileName,
                download.ContentType,
                content),
            cancellationToken);
    }
}

