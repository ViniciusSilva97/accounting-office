using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Domain.BusinessFiles;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.UnifiedFiles;

public sealed record BusinessFileBatchUpload(
    BusinessFileUpload Upload,
    long SizeBytes);

public sealed record QueueOfficeBusinessFileBatchCommand(
    Guid ActorId,
    Guid ClientId,
    IReadOnlyList<BusinessFileBatchUpload> Uploads);

public sealed record QueuePortalBusinessFileBatchCommand(
    Guid ClientId,
    Guid ContactId,
    IReadOnlyList<BusinessFileBatchUpload> Uploads);

public sealed record BusinessFileBatchItemResult(
    string FileName,
    BusinessFileSnapshot? File,
    bool WasDuplicate,
    string? Failure);

public sealed record BusinessFileBatchResult(
    IReadOnlyList<BusinessFileBatchItemResult> Items)
{
    public int Total => Items.Count;
    public int Queued => Items.Count(item => item.File?.Status == BusinessFileStatus.Queued
        && !item.WasDuplicate);
    public int Duplicates => Items.Count(item => item.WasDuplicate);
    public int Rejected => Items.Count(item => item.Failure is not null);
}

public sealed class QueueBusinessFileBatchHandler(UploadBusinessFileHandler upload)
{
    public const int MaximumFiles = 20;
    public const long MaximumFileSizeBytes = 10 * 1024 * 1024;
    public const long MaximumBatchSizeBytes = 50 * 1024 * 1024;

    public async Task<BusinessFileBatchResult> HandleOfficeAsync(
        QueueOfficeBusinessFileBatchCommand command,
        CancellationToken cancellationToken)
    {
        ValidateBatch(command.Uploads);
        var results = new List<BusinessFileBatchItemResult>(command.Uploads.Count);
        foreach (var item in command.Uploads)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsBusinessFile(item.Upload.FileName, out var failure))
            {
                results.Add(Rejected(item, failure));
                continue;
            }

            try
            {
                var result = await upload.QueueWithResultAsync(
                    new UploadBusinessFileCommand(
                        command.ActorId,
                        command.ClientId,
                        item.Upload),
                    cancellationToken);
                results.Add(Accepted(item, result));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (DomainAuthorizationException)
            {
                throw;
            }
            catch (DomainNotFoundException)
            {
                throw;
            }
            catch (DomainException exception)
            {
                results.Add(Rejected(item, exception.Message));
            }
            catch
            {
                results.Add(Rejected(
                    item,
                    "O arquivo não pôde ser armazenado com segurança."));
            }
        }

        return new BusinessFileBatchResult(results);
    }

    public async Task<BusinessFileBatchResult> HandlePortalAsync(
        QueuePortalBusinessFileBatchCommand command,
        CancellationToken cancellationToken)
    {
        ValidateBatch(command.Uploads);
        var results = new List<BusinessFileBatchItemResult>(command.Uploads.Count);
        foreach (var item in command.Uploads)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsBusinessFile(item.Upload.FileName, out var failure))
            {
                results.Add(Rejected(item, failure));
                continue;
            }

            try
            {
                var result = await upload.QueuePortalWithResultAsync(
                    new UploadPortalBusinessFileCommand(
                        command.ClientId,
                        command.ContactId,
                        item.Upload),
                    cancellationToken);
                results.Add(Accepted(item, result));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (DomainAuthorizationException)
            {
                throw;
            }
            catch (DomainNotFoundException)
            {
                throw;
            }
            catch (DomainException exception)
            {
                results.Add(Rejected(item, exception.Message));
            }
            catch
            {
                results.Add(Rejected(
                    item,
                    "O arquivo não pôde ser armazenado com segurança."));
            }
        }

        return new BusinessFileBatchResult(results);
    }

    private static void ValidateBatch(IReadOnlyList<BusinessFileBatchUpload> uploads)
    {
        if (uploads.Count == 0)
        {
            throw new DomainValidationException("Selecione pelo menos um arquivo para o lote.");
        }

        if (uploads.Count > MaximumFiles)
        {
            throw new DomainValidationException(
                $"Envie no máximo {MaximumFiles} arquivos por lote.");
        }

        if (uploads.Any(item => item.SizeBytes <= 0))
        {
            throw new DomainValidationException("O lote contém um arquivo vazio.");
        }

        if (uploads.Any(item => item.SizeBytes > MaximumFileSizeBytes))
        {
            throw new DomainValidationException("Cada arquivo do lote deve ter no máximo 10 MB.");
        }

        if (uploads.Sum(item => item.SizeBytes) > MaximumBatchSizeBytes)
        {
            throw new DomainValidationException("O lote deve ter no máximo 50 MB.");
        }
    }

    private static bool IsBusinessFile(string fileName, out string failure)
    {
        try
        {
            if (UnifiedFileIntakeHandler.Classify(fileName) == UnifiedFileKind.BusinessFile)
            {
                failure = string.Empty;
                return true;
            }

            failure = "O envio em lote aceita somente arquivos analisáveis.";
            return false;
        }
        catch (DomainValidationException exception)
        {
            failure = exception.Message;
            return false;
        }
    }

    private static BusinessFileBatchItemResult Accepted(
        BusinessFileBatchUpload item,
        BusinessFileUploadResult result) =>
        new(item.Upload.FileName, result.File, result.WasDuplicate, null);

    private static BusinessFileBatchItemResult Rejected(
        BusinessFileBatchUpload item,
        string failure) =>
        new(item.Upload.FileName, null, false, failure);
}
