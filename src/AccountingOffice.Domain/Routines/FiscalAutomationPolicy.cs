using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;

namespace AccountingOffice.Domain.Routines;

public enum FiscalAutomationStatus { Active, Paused, Processing, NeedsReview, Failed }
public enum FiscalAutomationFailure { None, ConfigurationChanged, PreparationChanged, ActorUnavailable,
    ResponsibleUnavailable, ClientUnavailable, OfficeUnavailable, SourceChanged, TimezoneChanged,
    BacklogExceeded, TechnicalFailure, LeaseExpired, PeriodLimit }
public enum FiscalAutomationOutcome { Created, Existing, Blocked, TechnicalFailure, LeaseExpired }

public sealed class FiscalAutomationPolicy : Entity
{
    private FiscalAutomationPolicy() { }
    public FiscalAutomationPolicy(FiscalAutomationAuthorization authorization, DateTimeOffset dueAt)
    {
        OfficeId = authorization.OfficeId; ClientId = authorization.ClientId; RecurrenceId = authorization.RecurrenceId;
        Activate(authorization, dueAt);
    }
    public Guid OfficeId { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid RecurrenceId { get; private set; }
    public Guid AuthorizationId { get; private set; }
    public int Version { get; private set; }
    public int ExpectedControlVersion { get; private set; }
    public FiscalAutomationStatus Status { get; private set; }
    public FiscalAutomationFailure Failure { get; private set; }
    public DateTimeOffset NextDueAt { get; private set; }
    public DateTimeOffset? NextAttemptAt { get; private set; }
    public DateTimeOffset? LastAttemptAt { get; private set; }
    public DateTimeOffset? LastCompletedAt { get; private set; }
    public DateTimeOffset? LeaseUntil { get; private set; }
    public Guid? AttemptId { get; private set; }
    public int Attempts { get; private set; }
    public void Activate(FiscalAutomationAuthorization authorization, DateTimeOffset dueAt)
    {
        if (authorization.RecurrenceId != RecurrenceId || authorization.OfficeId != OfficeId || authorization.ClientId != ClientId)
            throw new DomainValidationException("A autorização pertence a outra recorrência.");
        AuthorizationId = authorization.Id; ExpectedControlVersion = authorization.InitialControlVersion;
        Status = FiscalAutomationStatus.Active; Failure = FiscalAutomationFailure.None; NextDueAt = dueAt;
        Attempts = 0; AttemptId = null; LeaseUntil = null; NextAttemptAt = null; Version++;
    }
    public void Pause(TeamMember actor)
    {
        if (!actor.IsActive || actor.Role != TeamRole.Admin || actor.OfficeId != OfficeId)
            throw new DomainAuthorizationException("Somente administradores do escritório pausam a automação.");
        Status = FiscalAutomationStatus.Paused; AttemptId = null; LeaseUntil = null; Version++;
    }
    public FiscalAutomationAttempt Claim(DateOnly period, DateTimeOffset now)
    {
        if (Status != FiscalAutomationStatus.Active || Attempts >= 3 || NextDueAt > now || NextAttemptAt > now)
            throw new DomainConflictException("A automação não está disponível para esta tentativa.");
        Attempts++; LastAttemptAt = now; LeaseUntil = now.AddMinutes(2); Status = FiscalAutomationStatus.Processing;
        var attempt = new FiscalAutomationAttempt(this, period, now);
        AttemptId = attempt.Id; Version++;
        return attempt;
    }
    public bool Owns(FiscalAutomationAttempt attempt) => Status == FiscalAutomationStatus.Processing
        && AttemptId == attempt.Id && AuthorizationId == attempt.AuthorizationId && ExpectedControlVersion == attempt.ControlVersion;
    public void Complete(FiscalAutomationAttempt attempt, FiscalAutomationOutcome outcome, FiscalAutomationFailure failure,
        DateTimeOffset now, int nextControlVersion, DateTimeOffset nextDueAt)
    {
        if (!Owns(attempt)) throw new DomainConflictException("A tentativa foi substituída ou pausada.");
        if (!Enum.IsDefined(outcome) || !Enum.IsDefined(failure)
            || (outcome is FiscalAutomationOutcome.Created or FiscalAutomationOutcome.Existing
                && (nextControlVersion != ExpectedControlVersion + 1 || failure != FiscalAutomationFailure.None)))
            throw new DomainValidationException("O resultado não corresponde ao avanço automático esperado.");
        AttemptId = null; LeaseUntil = null; Failure = failure; Version++;
        if (outcome is FiscalAutomationOutcome.Created or FiscalAutomationOutcome.Existing)
        {
            ExpectedControlVersion = nextControlVersion; NextDueAt = nextDueAt; LastCompletedAt = now;
            Attempts = 0; NextAttemptAt = null; Status = FiscalAutomationStatus.Active;
        }
        else if (outcome == FiscalAutomationOutcome.Blocked) Status = FiscalAutomationStatus.NeedsReview;
        else
        {
            Status = Attempts >= 3 ? FiscalAutomationStatus.Failed : FiscalAutomationStatus.Active;
            NextAttemptAt = now.AddMinutes(Attempts == 1 ? 1 : 5);
        }
    }
}

public sealed class FiscalAutomationAttempt : Entity
{
    private FiscalAutomationAttempt() { }
    public FiscalAutomationAttempt(FiscalAutomationPolicy policy, DateOnly period, DateTimeOffset now)
    {
        OfficeId = policy.OfficeId; ClientId = policy.ClientId; RecurrenceId = policy.RecurrenceId;
        PolicyId = policy.Id; AuthorizationId = policy.AuthorizationId; ControlVersion = policy.ExpectedControlVersion;
        Period = period; Number = policy.Attempts; StartedAt = now;
    }
    public Guid OfficeId { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid RecurrenceId { get; private set; }
    public Guid PolicyId { get; private set; }
    public Guid AuthorizationId { get; private set; }
    public int ControlVersion { get; private set; }
    public DateOnly Period { get; private set; }
    public int Number { get; private set; }
    public DateTimeOffset StartedAt { get; private set; }
}
