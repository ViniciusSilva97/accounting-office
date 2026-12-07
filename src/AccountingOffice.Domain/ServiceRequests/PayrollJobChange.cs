using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.ServiceRequests;

public sealed class PayrollJobChange
{
    private PayrollJobChange() { }

    public Guid ClientId { get; private set; }
    public Guid EmploymentRequestId { get; private set; }
    public DateOnly EffectiveDate { get; private set; }
    public string JobTitle { get; private set; } = string.Empty;
    public Guid RecordedById { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }

    public static PayrollJobChange Plan(
        PayrollEmployment employment, string? jobTitle, DateOnly effectiveDate, Guid actorId, DateTimeOffset now)
    {
        if (employment.ExternalStatus != ExternalAdmissionStatus.Accepted)
        {
            throw new DomainConflictException("O vínculo precisa ter retorno aceito antes de registrar uma alteração de cargo.");
        }

        var title = jobTitle?.Trim();
        if (string.IsNullOrEmpty(title) || title.Length > 150)
        {
            throw new DomainValidationException("Informe um cargo com até 150 caracteres.");
        }

        if (effectiveDate < employment.ExpectedStartDate)
        {
            throw new DomainValidationException("A data prevista da alteração deve ser igual ou posterior ao início do vínculo.");
        }

        return new PayrollJobChange
        {
            ClientId = employment.ClientId,
            EmploymentRequestId = employment.RequestId,
            EffectiveDate = effectiveDate,
            JobTitle = title,
            RecordedById = actorId,
            RecordedAt = now,
        };
    }
}
