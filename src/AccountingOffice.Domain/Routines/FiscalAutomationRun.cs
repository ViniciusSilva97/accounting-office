using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Routines;

public sealed class FiscalAutomationRun : Entity
{
    public const string ExecutorName = "fiscal-monthly-v1";
    private FiscalAutomationRun() { }
    public FiscalAutomationRun(FiscalAutomationAttempt attempt, FiscalAutomationOutcome outcome,
        FiscalAutomationFailure failure, FiscalRoutine? routine, DateTimeOffset now)
    {
        var success = outcome is FiscalAutomationOutcome.Created or FiscalAutomationOutcome.Existing;
        var failureMatches = outcome switch
        {
            FiscalAutomationOutcome.TechnicalFailure => failure == FiscalAutomationFailure.TechnicalFailure,
            FiscalAutomationOutcome.LeaseExpired => failure == FiscalAutomationFailure.LeaseExpired,
            FiscalAutomationOutcome.Blocked => failure is not (FiscalAutomationFailure.None or FiscalAutomationFailure.TechnicalFailure or FiscalAutomationFailure.LeaseExpired),
            _ => failure == FiscalAutomationFailure.None,
        };
        if (!Enum.IsDefined(outcome) || !Enum.IsDefined(failure) || !failureMatches || (success
            ? failure != FiscalAutomationFailure.None || routine is null || routine.OfficeId != attempt.OfficeId
                || routine.ClientId != attempt.ClientId || routine.Period != attempt.Period
            : failure == FiscalAutomationFailure.None || routine is not null))
            throw new DomainValidationException("O resultado automático não corresponde à tentativa e à competência.");
        OfficeId = attempt.OfficeId; ClientId = attempt.ClientId; RecurrenceId = attempt.RecurrenceId;
        PolicyId = attempt.PolicyId; AuthorizationId = attempt.AuthorizationId; AttemptId = attempt.Id;
        ControlVersion = attempt.ControlVersion; Period = attempt.Period;
        Outcome = outcome; Failure = failure; RoutineId = routine?.Id; RecordedAt = now;
    }
    public Guid OfficeId { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid RecurrenceId { get; private set; }
    public Guid PolicyId { get; private set; }
    public Guid AuthorizationId { get; private set; }
    public Guid AttemptId { get; private set; }
    public string Executor { get; private set; } = ExecutorName;
    public int ControlVersion { get; private set; }
    public DateOnly Period { get; private set; }
    public FiscalAutomationOutcome Outcome { get; private set; }
    public FiscalAutomationFailure Failure { get; private set; }
    public Guid? RoutineId { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }
}
