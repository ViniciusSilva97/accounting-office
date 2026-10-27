using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.BusinessFiles;

public sealed class BusinessFileFinding : Entity
{
    private BusinessFileFinding()
    {
    }

    internal BusinessFileFinding(Guid analysisId, BusinessFileFindingData data)
    {
        if (analysisId == Guid.Empty)
        {
            throw new DomainValidationException("O achado deve pertencer a uma análise.");
        }

        if (!Enum.IsDefined(data.Severity))
        {
            throw new DomainValidationException("A severidade do achado é inválida.");
        }

        AnalysisId = analysisId;
        Code = Required(data.Code, 80, "Informe o código do achado.");
        Severity = data.Severity;
        Message = Required(data.Message, 2000, "Informe a descrição do achado.");
        Location = Optional(data.Location, 500);
        Suggestion = Optional(data.Suggestion, 2000);
    }

    public Guid AnalysisId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public BusinessFileFindingSeverity Severity { get; private set; }
    public string Message { get; private set; } = string.Empty;
    public string? Location { get; private set; }
    public string? Suggestion { get; private set; }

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

    private static string? Optional(string? value, int maximumLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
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

