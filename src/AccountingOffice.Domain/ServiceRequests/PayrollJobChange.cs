using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.ServiceRequests;

public sealed class PayrollJobChange
{
    private PayrollJobChange() { }

    public Guid ClientId { get; private set; }
    public Guid EmploymentRequestId { get; private set; }
    public DateOnly EffectiveDate { get; private set; }
    public int Revision { get; private set; }
    public string JobTitle { get; private set; } = string.Empty;
    public Guid RecordedById { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }
    public Guid? CancelledById { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public string? CancellationReason { get; private set; }
    public Guid? ConfirmedById { get; private set; }
    public DateTimeOffset? ConfirmedAt { get; private set; }
    public string? ConfirmationReference { get; private set; }

    public static PayrollJobChange Plan(
        PayrollEmployment employment, string? jobTitle, DateOnly effectiveDate, int revision, Guid actorId, DateTimeOffset now)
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
            Revision = revision,
            JobTitle = title,
            RecordedById = actorId,
            RecordedAt = now,
        };
    }

    public bool Confirm(string? reference, Guid actorId, DateTimeOffset now)
    {
        if (CancelledAt is not null)
        {
            throw new DomainConflictException("Uma previsão cancelada não pode ser confirmada.");
        }

        var normalized = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
        if (normalized?.Length > 120)
        {
            throw new DomainValidationException("Informe uma referência com até 120 caracteres.");
        }

        if (ConfirmedAt is not null)
        {
            if (normalized != ConfirmationReference)
            {
                throw new DomainConflictException("A alteração já foi confirmada com outra referência.");
            }

            return false;
        }

        ConfirmedById = actorId;
        ConfirmedAt = now;
        ConfirmationReference = normalized;
        return true;
    }

    public bool Cancel(string? reason, Guid actorId, DateTimeOffset now)
    {
        if (CancelledAt is not null)
        {
            return false;
        }

        if (ConfirmedAt is not null)
        {
            throw new DomainConflictException("Uma alteração confirmada não pode ser cancelada como previsão.");
        }

        var message = reason?.Trim();
        if (string.IsNullOrEmpty(message) || message.Length > 300)
        {
            throw new DomainValidationException("Informe um motivo de cancelamento com até 300 caracteres.");
        }

        CancelledById = actorId;
        CancelledAt = now;
        CancellationReason = message;
        return true;
    }
}
