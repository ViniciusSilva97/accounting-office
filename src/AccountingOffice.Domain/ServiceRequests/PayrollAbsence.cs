using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.ServiceRequests;

public sealed class PayrollAbsence
{
    private PayrollAbsence() { }

    public Guid Id { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid EmploymentRequestId { get; private set; }
    public DateOnly StartDate { get; private set; }
    public Guid RecordedById { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }
    public DateOnly? LastDay { get; private set; }
    public Guid? ClosedById { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }

    public static PayrollAbsence Start(PayrollEmployment employment, DateOnly startDate, Guid actorId, DateTimeOffset now)
    {
        if (employment.ExternalStatus != ExternalAdmissionStatus.Accepted)
        {
            throw new DomainConflictException("O vínculo precisa ter retorno aceito antes de registrar um afastamento.");
        }

        if (startDate < employment.ExpectedStartDate)
        {
            throw new DomainValidationException("O afastamento deve começar na data de início do vínculo ou depois dela.");
        }

        return new PayrollAbsence
        {
            Id = Guid.NewGuid(),
            ClientId = employment.ClientId,
            EmploymentRequestId = employment.RequestId,
            StartDate = startDate,
            RecordedById = actorId,
            RecordedAt = now,
        };
    }

    public bool Close(DateOnly lastDay, Guid actorId, DateTimeOffset now)
    {
        if (lastDay < StartDate)
        {
            throw new DomainValidationException("O último dia de afastamento deve ser igual ou posterior ao início.");
        }

        if (LastDay is { } recordedLastDay)
        {
            if (recordedLastDay != lastDay)
            {
                throw new DomainConflictException("O afastamento já foi encerrado com outra data.");
            }

            return false;
        }

        LastDay = lastDay;
        ClosedById = actorId;
        ClosedAt = now;
        return true;
    }
}
