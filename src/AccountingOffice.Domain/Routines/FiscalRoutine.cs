using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Routines;

public enum FiscalRoutineStep
{
    ReviewDocuments,
    ResolvePendingItems,
    ReleaseForExternalProcessing,
}

public sealed class FiscalRoutine : Entity
{
    private FiscalRoutine()
    {
    }

    public FiscalRoutine(Guid officeId, Guid clientId, DateOnly period)
    {
        if (period.Day != 1)
            throw new DomainValidationException("Informe uma competência mensal.");

        OfficeId = officeId;
        ClientId = clientId;
        Period = period;
    }

    public Guid OfficeId { get; private set; }
    public Guid ClientId { get; private set; }
    public DateOnly Period { get; private set; }
    public int CompletedSteps { get; private set; }

    public bool Complete(FiscalRoutineStep step)
    {
        if (!Enum.IsDefined(step))
            throw new DomainValidationException("Etapa fiscal inválida.");

        var position = (int)step;
        if (position < CompletedSteps)
            return false;

        if (position != CompletedSteps)
            throw new DomainValidationException("Conclua as etapas anteriores antes de avançar.");

        CompletedSteps++;
        return true;
    }
}
