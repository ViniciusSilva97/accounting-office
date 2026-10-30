using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.BusinessFiles;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class ProcessBusinessFileHandler(
    IBusinessFileRepository files,
    IBusinessFileStorage storage,
    BusinessFileHandlerCatalog catalog,
    IUnitOfWork unitOfWork,
    IApplicationClock clock,
    IBusinessFileProcessingLeaseProvider leaseProvider,
    BusinessFileProcessingCoordinator coordinator)
{
    private const int ProbeLength = 4096;

    public async Task<BusinessFileSnapshot> HandleAsync(
        Guid fileId,
        CancellationToken cancellationToken) =>
        await coordinator.RunAsync(
            () => ProcessWithLeaseAsync(fileId, cancellationToken),
            cancellationToken);

    internal async Task<BusinessFileSnapshot> HandleCoordinatedAsync(
        Guid fileId,
        CancellationToken cancellationToken) =>
        await ProcessWithLeaseAsync(fileId, cancellationToken);

    private async Task<BusinessFileSnapshot> ProcessWithLeaseAsync(
        Guid fileId,
        CancellationToken cancellationToken)
    {
        await using var lease = await leaseProvider.TryAcquireAsync(
            fileId,
            cancellationToken);
        if (lease is not null)
        {
            return await ProcessAsync(fileId, cancellationToken);
        }

        var current = await files.GetAsync(fileId, cancellationToken)
            ?? throw new DomainNotFoundException("Arquivo empresarial não encontrado.");
        return BusinessFileSnapshotFactory.Create(current);
    }

    private async Task<BusinessFileSnapshot> ProcessAsync(
        Guid fileId,
        CancellationToken cancellationToken)
    {
        var file = await files.GetAsync(fileId, cancellationToken)
            ?? throw new DomainNotFoundException("Arquivo empresarial não encontrado.");
        if (file.Status != BusinessFileStatus.Queued)
        {
            return BusinessFileSnapshotFactory.Create(file);
        }

        try
        {
            return await AnalyzeAsync(file, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            if (file.Status != BusinessFileStatus.Queued)
            {
                throw;
            }

            var failure = file.BeginAnalysis(
                "BusinessFileSafeReadHandler",
                "1.0.0",
                clock.UtcNow);
            files.AddAnalysis(failure);
            file.FailAnalysis(
                failure.Id,
                "O arquivo não pôde ser aberto para análise com segurança.",
                clock.UtcNow);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return BusinessFileSnapshotFactory.Create(file);
        }
    }

    private async Task<BusinessFileSnapshot> AnalyzeAsync(
        BusinessFile file,
        CancellationToken cancellationToken)
    {
        await using var content = await storage.OpenReadAsync(
            file.StorageKey,
            cancellationToken);
        var prefix = new byte[Math.Min(ProbeLength, checked((int)Math.Min(file.SizeBytes, int.MaxValue)))];
        var prefixLength = await content.ReadAsync(prefix, cancellationToken);
        Reset(content);
        var probe = new BusinessFileProbe(
            file.OriginalFileName,
            file.ContentType,
            file.SizeBytes,
            prefix.AsMemory(0, prefixLength));
        var handler = catalog.Resolve(probe);
        if (handler is null)
        {
            var unsupported = file.BeginAnalysis(
                "UnsupportedFormatHandler",
                "1.0.0",
                clock.UtcNow);
            files.AddAnalysis(unsupported);
            file.MarkUnsupported(unsupported.Id, clock.UtcNow);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return BusinessFileSnapshotFactory.Create(file);
        }

        var analysis = file.BeginAnalysis(handler.Name, handler.Version, clock.UtcNow);
        files.AddAnalysis(analysis);
        try
        {
            var detection = await handler.DetectAsync(probe, cancellationToken);
            Reset(content);
            var result = await handler.AnalyzeAsync(
                new BusinessFileAnalysisInput(file.Id, content, detection),
                cancellationToken);
            var references = file.CompleteAnalysis(
                analysis.Id,
                detection.Format,
                detection.LayoutVersion,
                result.Findings,
                result.References ?? [],
                clock.UtcNow);
            foreach (var finding in analysis.Findings)
            {
                files.AddFinding(finding);
            }

            foreach (var reference in references)
            {
                files.AddReference(reference);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            file.FailAnalysis(
                analysis.Id,
                "O arquivo não pôde ser analisado com segurança.",
                clock.UtcNow);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return BusinessFileSnapshotFactory.Create(file);
    }

    private static void Reset(Stream content)
    {
        if (!content.CanSeek)
        {
            throw new DomainValidationException(
                "O armazenamento deve permitir reiniciar a leitura do arquivo.");
        }

        content.Position = 0;
    }
}

