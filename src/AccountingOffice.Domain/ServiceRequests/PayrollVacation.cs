using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.ServiceRequests;

public sealed class PayrollVacation
{
    private PayrollVacation() { }

    public Guid Id { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid EmploymentRequestId { get; private set; }
    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }
    public Guid RecordedById { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }
    public Guid? CancelledById { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public string? CancellationReason { get; private set; }

    public static PayrollVacation Plan(
        PayrollEmployment employment, DateOnly startDate, DateOnly endDate, Guid actorId, DateTimeOffset now)
    {
        if (employment.ExternalStatus != ExternalAdmissionStatus.Accepted)
        {
            throw new DomainConflictException("O vínculo precisa ter retorno aceito antes de planejar férias.");
        }

        if (startDate < employment.ExpectedStartDate || endDate < startDate)
        {
            throw new DomainValidationException("Informe um período válido, com início igual ou posterior ao início do vínculo.");
        }

        return new PayrollVacation
        {
            Id = Guid.NewGuid(),
            ClientId = employment.ClientId,
            EmploymentRequestId = employment.RequestId,
            StartDate = startDate,
            EndDate = endDate,
            RecordedById = actorId,
            RecordedAt = now,
        };
    }

    public bool Cancel(string? reason, Guid actorId, DateTimeOffset now)
    {
        var message = reason?.Trim();
        if (string.IsNullOrEmpty(message) || message.Length > 300)
        {
            throw new DomainValidationException("Informe um motivo de cancelamento com até 300 caracteres.");
        }

        if (CancelledAt is not null)
        {
            if (message != CancellationReason)
            {
                throw new DomainConflictException("O planejamento já foi cancelado com outro motivo.");
            }

            return false;
        }

        CancelledById = actorId;
        CancelledAt = now;
        CancellationReason = message;
        return true;
    }
}
