using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.BusinessFiles;

public sealed class BusinessFile : Entity
{
    private readonly List<BusinessFileAnalysis> _analyses = [];
    private readonly List<BusinessFileArtifact> _artifacts = [];
    private readonly List<BusinessFileReference> _references = [];

    private BusinessFile()
    {
    }

    public Guid OfficeId { get; private set; }
    public Guid ClientId { get; private set; }
    public BusinessFileActorKind UploadedByKind { get; private set; }
    public Guid UploadedById { get; private set; }
    public string StorageKey { get; private set; } = string.Empty;
    public string OriginalFileName { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public long SizeBytes { get; private set; }
    public string Sha256 { get; private set; } = string.Empty;
    public BusinessFileStatus Status { get; private set; }
    public string? DetectedFormat { get; private set; }
    public string? DetectedLayoutVersion { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public IReadOnlyCollection<BusinessFileAnalysis> Analyses => _analyses.AsReadOnly();
    public IReadOnlyCollection<BusinessFileArtifact> Artifacts => _artifacts.AsReadOnly();
    public IReadOnlyCollection<BusinessFileReference> References => _references.AsReadOnly();

    public static BusinessFile Create(
        Guid officeId,
        Guid clientId,
        BusinessFileActorKind uploadedByKind,
        Guid uploadedById,
        StoredBusinessFileData file,
        DateTimeOffset now)
    {
        EnsureId(officeId, "O arquivo deve pertencer a um escritório.");
        EnsureId(clientId, "O arquivo deve pertencer a um cliente.");
        EnsureId(uploadedById, "O envio deve identificar seu autor.");
        if (!Enum.IsDefined(uploadedByKind))
        {
            throw new DomainValidationException("O tipo do autor é inválido.");
        }

        ValidateStoredFile(file);
        return new BusinessFile
        {
            OfficeId = officeId,
            ClientId = clientId,
            UploadedByKind = uploadedByKind,
            UploadedById = uploadedById,
            StorageKey = file.StorageKey.Trim(),
            OriginalFileName = file.OriginalFileName.Trim(),
            ContentType = file.ContentType.Trim(),
            SizeBytes = file.SizeBytes,
            Sha256 = file.Sha256.ToLowerInvariant(),
            Status = BusinessFileStatus.Received,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    public void Queue(DateTimeOffset now)
    {
        if (Status != BusinessFileStatus.Received)
        {
            throw new DomainConflictException(
                "Somente arquivos recém-recebidos podem entrar na fila.");
        }

        Status = BusinessFileStatus.Queued;
        UpdatedAt = now;
    }

    public void QueueForReanalysis(DateTimeOffset now)
    {
        if (Status is BusinessFileStatus.Received
            or BusinessFileStatus.Queued
            or BusinessFileStatus.Processing)
        {
            throw new DomainConflictException(
                "O arquivo já está aguardando ou executando uma análise.");
        }

        if (_analyses.Any(analysis => analysis.Status == BusinessFileAnalysisStatus.Running))
        {
            throw new DomainConflictException(
                "O arquivo possui uma análise em andamento.");
        }

        Status = BusinessFileStatus.Queued;
        UpdatedAt = now;
    }

    public BusinessFileAnalysis BeginAnalysis(
        string handlerName,
        string handlerVersion,
        DateTimeOffset now)
    {
        if (Status is not BusinessFileStatus.Received and not BusinessFileStatus.Queued)
        {
            throw new DomainConflictException("O arquivo não está disponível para análise.");
        }

        var analysis = BusinessFileAnalysis.Start(Id, handlerName, handlerVersion, now);
        _analyses.Add(analysis);
        Status = BusinessFileStatus.Processing;
        UpdatedAt = now;
        return analysis;
    }

    public void CompleteAnalysis(
        Guid analysisId,
        string detectedFormat,
        string detectedLayoutVersion,
        IEnumerable<BusinessFileFindingData> findings,
        DateTimeOffset now) =>
        CompleteAnalysis(
            analysisId,
            detectedFormat,
            detectedLayoutVersion,
            findings,
            [],
            now);

    public IReadOnlyCollection<BusinessFileReference> CompleteAnalysis(
        Guid analysisId,
        string detectedFormat,
        string detectedLayoutVersion,
        IEnumerable<BusinessFileFindingData> findings,
        IEnumerable<BusinessFileReferenceData> references,
        DateTimeOffset now)
    {
        var newReferences = BuildNewReferences(references, now);
        var analysis = GetRunningAnalysis(analysisId);
        DetectedFormat = Required(detectedFormat, 80, "Informe o formato detectado.");
        DetectedLayoutVersion = Required(
            detectedLayoutVersion,
            40,
            "Informe a versão do leiaute detectado.");
        analysis.Complete(findings, now);
        _references.AddRange(newReferences);
        Status = BusinessFileStatus.Completed;
        UpdatedAt = now;
        return newReferences;
    }

    public void MarkUnsupported(Guid analysisId, DateTimeOffset now)
    {
        var analysis = GetRunningAnalysis(analysisId);
        analysis.MarkUnsupported(now);
        Status = BusinessFileStatus.Unsupported;
        UpdatedAt = now;
    }

    public void FailAnalysis(Guid analysisId, string safeSummary, DateTimeOffset now)
    {
        var analysis = GetRunningAnalysis(analysisId);
        analysis.Fail(safeSummary, now);
        Status = BusinessFileStatus.Failed;
        UpdatedAt = now;
    }

    public BusinessFileArtifact AddArtifact(
        Guid analysisId,
        BusinessFileArtifactType type,
        StoredBusinessFileArtifactData file,
        DateTimeOffset now)
    {
        var analysis = _analyses.SingleOrDefault(item => item.Id == analysisId)
            ?? throw new DomainNotFoundException("A análise informada não pertence ao arquivo.");
        if (analysis.Status == BusinessFileAnalysisStatus.Running)
        {
            throw new DomainConflictException(
                "Finalize a análise antes de registrar um arquivo derivado.");
        }

        var artifact = new BusinessFileArtifact(Id, analysisId, type, file, now);
        _artifacts.Add(artifact);
        UpdatedAt = now;
        return artifact;
    }

    public IReadOnlyCollection<BusinessFileReference> RegisterReferences(
        IEnumerable<BusinessFileReferenceData> references,
        DateTimeOffset now)
    {
        if (Status != BusinessFileStatus.Completed)
        {
            throw new DomainConflictException(
                "Referências fiscais somente podem ser registradas após uma análise concluída.");
        }

        ArgumentNullException.ThrowIfNull(references);
        var added = BuildNewReferences(references, now);
        _references.AddRange(added);
        return added;
    }

    private List<BusinessFileReference> BuildNewReferences(
        IEnumerable<BusinessFileReferenceData> references,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(references);
        var added = new List<BusinessFileReference>();
        foreach (var data in references)
        {
            var reference = new BusinessFileReference(Id, data, now);
            if (_references.Concat(added).Any(item =>
                    item.Role == reference.Role
                    && item.Scheme == reference.Scheme
                    && item.ValueHash == reference.ValueHash))
            {
                continue;
            }

            added.Add(reference);
        }

        return added;
    }

    private BusinessFileAnalysis GetRunningAnalysis(Guid analysisId)
    {
        if (Status != BusinessFileStatus.Processing)
        {
            throw new DomainConflictException("O arquivo não possui uma análise em andamento.");
        }

        var analysis = _analyses.SingleOrDefault(item => item.Id == analysisId)
            ?? throw new DomainNotFoundException("A análise informada não pertence ao arquivo.");
        if (analysis.Status != BusinessFileAnalysisStatus.Running)
        {
            throw new DomainConflictException("A análise já foi encerrada.");
        }

        return analysis;
    }

    private static void ValidateStoredFile(StoredBusinessFileData file)
    {
        if (string.IsNullOrWhiteSpace(file.StorageKey)
            || string.IsNullOrWhiteSpace(file.OriginalFileName)
            || string.IsNullOrWhiteSpace(file.ContentType)
            || file.SizeBytes <= 0
            || !IsSha256(file.Sha256))
        {
            throw new DomainValidationException("O arquivo empresarial é inválido.");
        }

        if (file.StorageKey.Trim().Length > 500
            || file.OriginalFileName.Trim().Length > 255
            || file.ContentType.Trim().Length > 100)
        {
            throw new DomainValidationException("Os metadados do arquivo são muito longos.");
        }
    }

    private static bool IsSha256(string value) =>
        value.Length == 64 && value.All(Uri.IsHexDigit);

    private static void EnsureId(Guid value, string message)
    {
        if (value == Guid.Empty)
        {
            throw new DomainValidationException(message);
        }
    }

    private static string Required(string value, int maximumLength, string message)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainValidationException(message);
        }

        var normalized = value.Trim();
        if (normalized.Length > maximumLength)
        {
            throw new DomainValidationException(
                $"O conteúdo deve ter no máximo {maximumLength} caracteres.");
        }

        return normalized;
    }
}

