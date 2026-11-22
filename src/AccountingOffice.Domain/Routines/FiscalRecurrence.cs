using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;

namespace AccountingOffice.Domain.Routines;

public enum FiscalRecurrenceStatus { Paused, Active, NeedsReview }
public enum FiscalRecurrenceFailure { None, ClientUnavailable, ResponsibleUnavailable, ModelChanged }
public enum FiscalRecurrenceOutcome { Created, Existing, Blocked }

public sealed class FiscalRecurrence : Entity
{
    private FiscalRecurrence() { }

    public FiscalRecurrence(TeamMember actor, Guid clientId, DateOnly nextPeriod, Guid responsibleId,
        Guid? templateRevisionId, bool enabled, DateTimeOffset now)
    {
        if (clientId == Guid.Empty) throw new DomainValidationException("Informe um cliente válido.");
        OfficeId = actor.OfficeId;
        ClientId = clientId;
        Configure(actor, nextPeriod, responsibleId, templateRevisionId, enabled, null, now);
    }

    public Guid OfficeId { get; private set; }
    public Guid ClientId { get; private set; }
    public string Mode { get; private set; } = "Assisted";
    public int Version { get; private set; }
    public DateOnly NextPeriod { get; private set; }
    public Guid ResponsibleId { get; private set; }
    // Anchor identifies an immutable catalog family; each run explicitly approves its applicable revision.
    public Guid? TemplateRevisionId { get; private set; }
    public FiscalRecurrenceStatus Status { get; private set; }
    public FiscalRecurrenceFailure Failure { get; private set; }
    public Guid UpdatedById { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    // UpdatedById retains the last human author; automatic writes have separate immutable receipts.
    public bool LastChangeWasAutomatic { get; private set; }

    public static string ValidateConfiguration(DateOnly period, Guid responsibleId, Guid? templateRevisionId,
        string? reason, DateOnly? previousPeriod)
    {
        if (period.Day != 1 || period == DateOnly.MinValue || period.Year > 9998
            || responsibleId == Guid.Empty || templateRevisionId == Guid.Empty)
            throw new DomainValidationException("Informe competência mensal e responsável válidos.");
        var text = reason?.Trim() ?? "";
        if (text.Length > 500 || (previousPeriod.HasValue && previousPeriod != period && text.Length == 0))
            throw new DomainValidationException("Para alterar a próxima competência, informe um motivo de até 500 caracteres.");
        return text;
    }

    public void Configure(TeamMember actor, DateOnly nextPeriod, Guid responsibleId,
        Guid? templateRevisionId, bool enabled, string? reason, DateTimeOffset now)
    {
        RequireAdmin(actor);
        ValidateConfiguration(nextPeriod, responsibleId, templateRevisionId, reason, Version == 0 ? null : NextPeriod);
        NextPeriod = nextPeriod;
        ResponsibleId = responsibleId;
        TemplateRevisionId = templateRevisionId;
        Status = enabled ? FiscalRecurrenceStatus.Active : FiscalRecurrenceStatus.Paused;
        Failure = FiscalRecurrenceFailure.None;
        Changed(actor, now);
    }

    public bool Pause(TeamMember actor, DateTimeOffset now)
    {
        RequireAdmin(actor);
        if (Status == FiscalRecurrenceStatus.Paused) return false;
        Status = FiscalRecurrenceStatus.Paused;
        Failure = FiscalRecurrenceFailure.None;
        Changed(actor, now);
        return true;
    }

    public void Complete(FiscalRecurrenceRun run, TeamMember actor, DateTimeOffset now)
    {
        RequireAdmin(actor);
        if (Status != FiscalRecurrenceStatus.Active || run.RecurrenceId != Id || run.Period != NextPeriod
            || run.ControlVersion != Version || run.ExecutedById != actor.Id)
            throw new DomainConflictException("A recorrência mudou. Confira uma nova prévia.");
        if (run.Outcome == FiscalRecurrenceOutcome.Blocked)
        {
            Status = FiscalRecurrenceStatus.NeedsReview;
            Failure = run.Failure;
        }
        else
        {
            NextPeriod = NextPeriod.AddMonths(1);
            Failure = FiscalRecurrenceFailure.None;
        }
        Changed(actor, now);
    }

    private void RequireAdmin(TeamMember actor)
    {
        if (!actor.IsActive || actor.Role != TeamRole.Admin || actor.OfficeId != OfficeId)
            throw new DomainAuthorizationException("Somente administradores ativos do escritório podem gerenciar a recorrência.");
    }

    private void Changed(TeamMember actor, DateTimeOffset now)
    {
        Version = checked(Version + 1);
        UpdatedById = actor.Id;
        UpdatedAt = now;
        LastChangeWasAutomatic = false;
    }

    public void AdvanceAutomatically(FiscalAutomationRun run)
    {
        if (Status != FiscalRecurrenceStatus.Active || run.RecurrenceId != Id || run.OfficeId != OfficeId
            || run.ClientId != ClientId || run.ControlVersion != Version || run.Period != NextPeriod
            || run.Outcome is not (FiscalAutomationOutcome.Created or FiscalAutomationOutcome.Existing))
            throw new DomainConflictException("O resultado automático não corresponde ao cursor atual.");
        NextPeriod = NextPeriod.AddMonths(1);
        Version = checked(Version + 1);
        UpdatedAt = run.RecordedAt;
        LastChangeWasAutomatic = true;
    }
}
