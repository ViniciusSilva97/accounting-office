using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.BusinessFiles;

public sealed class BusinessFileAnalysis : Entity
{
    private readonly List<BusinessFileFinding> _findings = [];

    private BusinessFileAnalysis()
    {
    }

    private BusinessFileAnalysis(
        Guid businessFileId,
        string handlerName,
        string handlerVersion,
        DateTimeOffset startedAt)
    {
        if (businessFileId == Guid.Empty)
        {
            throw new DomainValidationException("A análise deve pertencer a um arquivo.");
        }

        BusinessFileId = businessFileId;
        HandlerName = Required(handlerName, 120, "Informe o adaptador da análise.");
        HandlerVersion = Required(handlerVersion, 40, "Informe a versão do adaptador.");
        Status = BusinessFileAnalysisStatus.Running;
        StartedAt = startedAt;
    }

    public Guid BusinessFileId { get; private set; }
    public string HandlerName { get; private set; } = string.Empty;
    public string HandlerVersion { get; private set; } = string.Empty;
    public BusinessFileAnalysisStatus Status { get; private set; }
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public string? FailureSummary { get; private set; }
    public IReadOnlyCollection<BusinessFileFinding> Findings => _findings.AsReadOnly();

    internal static BusinessFileAnalysis Start(
        Guid businessFileId,
        string handlerName,
        string handlerVersion,
        DateTimeOffset startedAt) =>
        new(businessFileId, handlerName, handlerVersion, startedAt);

    internal void Complete(
        IEnumerable<BusinessFileFindingData> findings,
        DateTimeOffset completedAt)
    {
        EnsureRunning();
        EnsureCompletionTime(completedAt);
        foreach (var finding in findings)
        {
            _findings.Add(new BusinessFileFinding(Id, finding));
        }

        Status = BusinessFileAnalysisStatus.Succeeded;
        CompletedAt = completedAt;
    }

    internal void MarkUnsupported(DateTimeOffset completedAt)
    {
        EnsureRunning();
        EnsureCompletionTime(completedAt);
        Status = BusinessFileAnalysisStatus.Unsupported;
        CompletedAt = completedAt;
    }

    internal void Fail(string failureSummary, DateTimeOffset completedAt)
    {
        EnsureRunning();
        EnsureCompletionTime(completedAt);
        FailureSummary = Required(
            failureSummary,
            1000,
            "Informe um resumo seguro da falha de processamento.");
        Status = BusinessFileAnalysisStatus.Failed;
        CompletedAt = completedAt;
    }

    private void EnsureRunning()
    {
        if (Status != BusinessFileAnalysisStatus.Running)
        {
            throw new DomainConflictException("A análise já foi encerrada.");
        }
    }

    private void EnsureCompletionTime(DateTimeOffset completedAt)
    {
        if (completedAt < StartedAt)
        {
            throw new DomainValidationException(
                "A conclusão da análise não pode ocorrer antes do início.");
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

