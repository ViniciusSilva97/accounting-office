using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Application.Documents;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;

namespace AccountingOffice.Application.UnifiedFiles;

public enum UnifiedFileKind
{
    Document,
    BusinessFile,
}

public sealed record UnifiedFileUpload(
    Stream Content,
    string FileName,
    string ContentType);

public sealed record UploadPortalUnifiedFileCommand(
    Guid ClientId,
    Guid ContactId,
    string? Title,
    ClientDocumentCategory Category,
    DateOnly? Competence,
    UnifiedFileUpload Upload);

public sealed record UploadOfficeUnifiedFileCommand(
    Guid ActorId,
    Guid ClientId,
    string? Title,
    ClientDocumentCategory Category,
    DateOnly? Competence,
    UnifiedFileUpload Upload);

public sealed record UnifiedFileIntakeResult(
    UnifiedFileKind Kind,
    ClientDocumentSnapshot? Document,
    BusinessFileSnapshot? BusinessFile,
    bool WasDuplicate);

public sealed class UnifiedFileIntakeHandler(
    UploadPortalDocumentHandler uploadPortalDocument,
    UploadOfficeDocumentHandler uploadOfficeDocument,
    UploadBusinessFileHandler uploadBusinessFile)
{
    private static readonly HashSet<string> DocumentExtensions =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf",
            ".png",
            ".jpg",
            ".jpeg",
        };

    private static readonly HashSet<string> BusinessExtensions =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ".xml",
            ".txt",
            ".csv",
            ".ofx",
            ".afd",
            ".aej",
            ".rem",
            ".ret",
        };

    public async Task<UnifiedFileIntakeResult> HandlePortalAsync(
        UploadPortalUnifiedFileCommand command,
        CancellationToken cancellationToken)
    {
        var kind = Classify(command.Upload.FileName);
        if (kind == UnifiedFileKind.Document)
        {
            var document = await uploadPortalDocument.HandleAsync(
                new UploadPortalDocumentCommand(
                    command.ClientId,
                    command.ContactId,
                    ResolveTitle(command.Title, command.Upload.FileName),
                    command.Category,
                    command.Competence,
                    ToDocumentUpload(command.Upload)),
                cancellationToken);
            return new UnifiedFileIntakeResult(kind, document, null, false);
        }

        var result = await uploadBusinessFile.HandlePortalWithResultAsync(
            new UploadPortalBusinessFileCommand(
                command.ClientId,
                command.ContactId,
                ToBusinessUpload(command.Upload)),
            cancellationToken);
        return new UnifiedFileIntakeResult(kind, null, result.File, result.WasDuplicate);
    }

    public async Task<UnifiedFileIntakeResult> HandleOfficeAsync(
        UploadOfficeUnifiedFileCommand command,
        CancellationToken cancellationToken)
    {
        var kind = Classify(command.Upload.FileName);
        if (kind == UnifiedFileKind.Document)
        {
            var document = await uploadOfficeDocument.HandleAsync(
                new UploadOfficeDocumentCommand(
                    command.ActorId,
                    command.ClientId,
                    ResolveTitle(command.Title, command.Upload.FileName),
                    command.Category,
                    command.Competence,
                    ToDocumentUpload(command.Upload)),
                cancellationToken);
            return new UnifiedFileIntakeResult(kind, document, null, false);
        }

        var result = await uploadBusinessFile.HandleWithResultAsync(
            new UploadBusinessFileCommand(
                command.ActorId,
                command.ClientId,
                ToBusinessUpload(command.Upload)),
            cancellationToken);
        return new UnifiedFileIntakeResult(kind, null, result.File, result.WasDuplicate);
    }

    public static UnifiedFileKind Classify(string fileName)
    {
        var safeName = Path.GetFileName(fileName.Replace('\\', '/'));
        var extension = Path.GetExtension(safeName);
        if (DocumentExtensions.Contains(extension))
        {
            return UnifiedFileKind.Document;
        }

        if (BusinessExtensions.Contains(extension))
        {
            return UnifiedFileKind.BusinessFile;
        }

        throw new DomainValidationException(
            "Envie PDF, PNG, JPEG, XML, TXT, CSV, OFX, AFD, AEJ, REM ou RET.");
    }

    private static string ResolveTitle(string? title, string fileName)
    {
        if (!string.IsNullOrWhiteSpace(title))
        {
            return title.Trim();
        }

        var fallback = Path.GetFileNameWithoutExtension(
            Path.GetFileName(fileName.Replace('\\', '/'))).Trim();
        return string.IsNullOrWhiteSpace(fallback) ? "Documento enviado" : fallback;
    }

    private static ClientDocumentUpload ToDocumentUpload(UnifiedFileUpload upload) =>
        new(upload.Content, upload.FileName, upload.ContentType);

    private static BusinessFileUpload ToBusinessUpload(UnifiedFileUpload upload) =>
        new(upload.Content, upload.FileName, upload.ContentType);
}

