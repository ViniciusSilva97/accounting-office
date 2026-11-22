using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;

namespace AccountingOffice.Domain.Routines;

public enum FiscalAutomationDecision { Approved, Revoked }

// A human decision about preparation, never a receipt of system execution.
public sealed class FiscalAutomationApproval : Entity
{
    public const string CurrentPolicy = "monthly-preparation-v1";
    private FiscalAutomationApproval() { }

    public FiscalAutomationApproval(FiscalRecurrence rule, TeamMember actor, FiscalAutomationApproval? previous,
        FiscalAutomationDecision decision, Guid? templateRevisionId, Guid? checklistRevisionId,
        string timezone, string reason, DateTimeOffset now)
    {
        if (!actor.IsActive || actor.Role != TeamRole.Admin || actor.OfficeId != rule.OfficeId)
            throw new DomainAuthorizationException("Somente administradores ativos podem revisar a autorização automática.");
        if (!Enum.IsDefined(decision) || string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 500
            || string.IsNullOrWhiteSpace(timezone) || timezone.Length > 100
            || (previous is not null && (previous.RecurrenceId != rule.Id || previous.OfficeId != rule.OfficeId
                || previous.ClientId != rule.ClientId)))
            throw new DomainValidationException("Confira a decisão, o motivo e a configuração da autorização.");
        if (decision == FiscalAutomationDecision.Approved
            && (rule.Status != FiscalRecurrenceStatus.Active || templateRevisionId == Guid.Empty
                || checklistRevisionId == Guid.Empty || (templateRevisionId.HasValue && checklistRevisionId.HasValue)
                || rule.TemplateRevisionId.HasValue != templateRevisionId.HasValue))
            throw new DomainValidationException("A aprovação exige recorrência assistida ativa e uma única origem conferida.");
        if (decision == FiscalAutomationDecision.Revoked && previous?.Decision != FiscalAutomationDecision.Approved)
            throw new DomainConflictException("Não há aprovação preparada para revogar.");
        OfficeId = rule.OfficeId;
        ClientId = rule.ClientId;
        RecurrenceId = rule.Id;
        Sequence = checked((previous?.Sequence ?? 0) + 1);
        PreviousId = previous?.Id;
        Decision = decision;
        ActorId = actor.Id;
        Reason = reason.Trim();
        RecordedAt = now;
        // Revocation refers to the approved snapshot, even after the assisted rule changes.
        ControlVersion = decision == FiscalAutomationDecision.Approved ? rule.Version : previous!.ControlVersion;
        FirstPeriod = decision == FiscalAutomationDecision.Approved ? rule.NextPeriod : previous!.FirstPeriod;
        ResponsibleId = decision == FiscalAutomationDecision.Approved ? rule.ResponsibleId : previous!.ResponsibleId;
        TemplateRevisionId = decision == FiscalAutomationDecision.Approved ? templateRevisionId : previous!.TemplateRevisionId;
        ChecklistRevisionId = decision == FiscalAutomationDecision.Approved ? checklistRevisionId : previous!.ChecklistRevisionId;
        Timezone = decision == FiscalAutomationDecision.Approved ? timezone : previous!.Timezone;
        Policy = decision == FiscalAutomationDecision.Approved ? CurrentPolicy : previous!.Policy;
    }

    public Guid OfficeId { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid RecurrenceId { get; private set; }
    public int Sequence { get; private set; }
    public Guid? PreviousId { get; private set; }
    public FiscalAutomationDecision Decision { get; private set; }
    public int ControlVersion { get; private set; }
    public DateOnly FirstPeriod { get; private set; }
    public Guid ResponsibleId { get; private set; }
    public Guid? TemplateRevisionId { get; private set; }
    public Guid? ChecklistRevisionId { get; private set; }
    public string Timezone { get; private set; } = "";
    public string Policy { get; private set; } = CurrentPolicy;
    public Guid ActorId { get; private set; }
    public string Reason { get; private set; } = "";
    public DateTimeOffset RecordedAt { get; private set; }

    public bool Matches(FiscalRecurrence rule, Guid? templateRevisionId, Guid? checklistRevisionId, string timezone) =>
        Decision == FiscalAutomationDecision.Approved && Policy == CurrentPolicy
        && RecurrenceId == rule.Id && OfficeId == rule.OfficeId && ClientId == rule.ClientId
        && rule.Status == FiscalRecurrenceStatus.Active && ControlVersion == rule.Version
        && FirstPeriod == rule.NextPeriod && ResponsibleId == rule.ResponsibleId
        && TemplateRevisionId == templateRevisionId && ChecklistRevisionId == checklistRevisionId && Timezone == timezone;
}
