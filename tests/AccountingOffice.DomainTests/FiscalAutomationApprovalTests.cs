using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class FiscalAutomationApprovalTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 21, 12, 0, 0, TimeSpan.Zero);
    private static TeamMember Admin() => new(Guid.NewGuid(), "admin@example.com", "Admin", TeamRole.Admin, Now);
    private static FiscalAutomationApproval Decision(FiscalRecurrence rule, TeamMember actor,
        FiscalAutomationApproval? previous = null, FiscalAutomationDecision decision = FiscalAutomationDecision.Approved,
        Guid? template = null, Guid? checklist = null, string timezone = "America/Sao_Paulo", string reason = " Conferência ") =>
        new(rule, actor, previous, decision, template, checklist, timezone, reason, Now);

    [Fact]
    public void Approval_and_revocation_preserve_original_snapshot_and_never_execute_assisted_rule()
    {
        var actor = Admin();
        var rule = new FiscalRecurrence(actor, Guid.NewGuid(), new(2057, 1, 1), actor.Id, null, true, Now);
        var checklist = Guid.NewGuid();
        var approved = Decision(rule, actor, checklist: checklist);
        Assert.Equal(1, approved.Sequence);
        Assert.Null(approved.PreviousId);
        Assert.Equal("Conferência", approved.Reason);
        Assert.Equal(FiscalAutomationApproval.CurrentPolicy, approved.Policy);
        Assert.Equal(actor.Id, approved.ActorId);
        Assert.Equal(Now, approved.RecordedAt);
        Assert.True(approved.Matches(rule, null, checklist, "America/Sao_Paulo"));
        Assert.False(approved.Matches(rule, null, Guid.NewGuid(), approved.Timezone));
        Assert.False(approved.Matches(rule, null, checklist, "UTC"));
        rule.Pause(actor, Now);
        Assert.False(approved.Matches(rule, null, checklist, approved.Timezone));
        var revoked = Decision(rule, actor, approved, FiscalAutomationDecision.Revoked);
        Assert.Equal(2, revoked.Sequence);
        Assert.Equal(approved.Id, revoked.PreviousId);
        Assert.Equal(approved.ControlVersion, revoked.ControlVersion);
        Assert.Equal(approved.FirstPeriod, revoked.FirstPeriod);
        Assert.Equal(approved.ChecklistRevisionId, revoked.ChecklistRevisionId);
        Assert.Equal(approved.ResponsibleId, revoked.ResponsibleId);
        Assert.Equal(approved.Timezone, revoked.Timezone);
        Assert.False(revoked.Matches(rule, null, checklist, approved.Timezone));
        Assert.Equal(new DateOnly(2057, 1, 1), rule.NextPeriod);
        Assert.Equal("Assisted", rule.Mode);
        Assert.Throws<DomainConflictException>(() => Decision(rule, actor, revoked, FiscalAutomationDecision.Revoked));
        Assert.Throws<DomainValidationException>(() => Decision(rule, actor));
        rule.Configure(actor, rule.NextPeriod, actor.Id, null, true, null, Now);
        Assert.Equal(3, Decision(rule, actor, revoked).Sequence);
    }

    [Fact]
    public void Invalid_decisions_sources_reasons_scope_and_authority_are_rejected()
    {
        var actor = Admin();
        var rule = new FiscalRecurrence(actor, Guid.NewGuid(), new(2057, 1, 1), actor.Id, null, true, Now);
        foreach (var reason in new[] { "", " ", new string('x', 501) })
            Assert.Throws<DomainValidationException>(() => Decision(rule, actor, reason: reason));
        foreach (var timezone in new[] { "", " ", new string('x', 101) })
            Assert.Throws<DomainValidationException>(() => Decision(rule, actor, timezone: timezone));
        Assert.Throws<DomainValidationException>(() => Decision(rule, actor, decision: (FiscalAutomationDecision)99));
        Assert.Throws<DomainValidationException>(() => Decision(rule, actor, template: Guid.Empty));
        Assert.Throws<DomainValidationException>(() => Decision(rule, actor, checklist: Guid.Empty));
        Assert.Throws<DomainValidationException>(() => Decision(rule, actor, template: Guid.NewGuid(), checklist: Guid.NewGuid()));
        Assert.Throws<DomainValidationException>(() => Decision(rule, actor, template: Guid.NewGuid()));
        Assert.Throws<DomainConflictException>(() => Decision(rule, actor, decision: FiscalAutomationDecision.Revoked));
        var otherRule = new FiscalRecurrence(actor, Guid.NewGuid(), new(2057, 1, 1), actor.Id, null, true, Now);
        Assert.Throws<DomainValidationException>(() => Decision(rule, actor, Decision(otherRule, actor)));
        Assert.Throws<DomainAuthorizationException>(() => Decision(rule, Admin()));
        foreach (var role in new[] { TeamRole.Analyst, TeamRole.Accountant, TeamRole.Viewer })
            Assert.Throws<DomainAuthorizationException>(() => Decision(rule,
                new TeamMember(actor.OfficeId, "test@example.com", "Consulta", role, Now)));
        actor.ChangeAccess(actor, TeamRole.Admin, false, Now);
        Assert.Throws<DomainAuthorizationException>(() => Decision(rule, actor));
    }

    [Fact]
    public void Catalog_approval_uses_explicit_revision_and_is_stale_after_assisted_progress()
    {
        var actor = Admin();
        var anchor = Guid.NewGuid();
        var rule = new FiscalRecurrence(actor, Guid.NewGuid(), new(2057, 1, 1), actor.Id, anchor, true, Now);
        Assert.Throws<DomainValidationException>(() => Decision(rule, actor));
        var approved = Decision(rule, actor, template: anchor);
        Assert.True(approved.Matches(rule, anchor, null, approved.Timezone));
        var run = new FiscalRecurrenceRun(rule, actor, FiscalRecurrenceOutcome.Created, FiscalRecurrenceFailure.None,
            new FiscalRoutine(actor.OfficeId, rule.ClientId, rule.NextPeriod), Now);
        rule.Complete(run, actor, Now);
        Assert.False(approved.Matches(rule, anchor, null, approved.Timezone));
        Assert.Equal(new DateOnly(2057, 1, 1), approved.FirstPeriod);
    }
}
