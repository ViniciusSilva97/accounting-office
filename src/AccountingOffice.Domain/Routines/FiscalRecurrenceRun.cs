using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;

namespace AccountingOffice.Domain.Routines;

public sealed class FiscalRecurrenceRun : Entity
{
    private FiscalRecurrenceRun() { }

    public FiscalRecurrenceRun(FiscalRecurrence recurrence, TeamMember actor, FiscalRecurrenceOutcome outcome,
        FiscalRecurrenceFailure failure, FiscalRoutine? routine, DateTimeOffset now)
    {
        if (!actor.IsActive || actor.Role != TeamRole.Admin || actor.OfficeId != recurrence.OfficeId)
            throw new DomainAuthorizationException("Execução assistida exige administrador do escritório.");
        if (!Enum.IsDefined(outcome) || !Enum.IsDefined(failure)
            || recurrence.Status != FiscalRecurrenceStatus.Active
            || (outcome == FiscalRecurrenceOutcome.Blocked ? failure == FiscalRecurrenceFailure.None || routine is not null
                : failure != FiscalRecurrenceFailure.None || routine is null || routine.OfficeId != recurrence.OfficeId
                    || routine.ClientId != recurrence.ClientId || routine.Period != recurrence.NextPeriod))
            throw new DomainValidationException("O recibo não corresponde à competência e ao resultado da recorrência.");
        OfficeId = recurrence.OfficeId;
        ClientId = recurrence.ClientId;
        RecurrenceId = recurrence.Id;
        ControlVersion = recurrence.Version;
        Period = recurrence.NextPeriod;
        ResponsibleId = recurrence.ResponsibleId;
        ExecutedById = actor.Id;
        Outcome = outcome;
        Failure = failure;
        RoutineId = routine?.Id;
        RecordedAt = now;
    }

    public Guid OfficeId { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid RecurrenceId { get; private set; }
    public int ControlVersion { get; private set; }
    public DateOnly Period { get; private set; }
    public Guid ResponsibleId { get; private set; }
    public Guid ExecutedById { get; private set; }
    public FiscalRecurrenceOutcome Outcome { get; private set; }
    public FiscalRecurrenceFailure Failure { get; private set; }
    public Guid? RoutineId { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }
}
