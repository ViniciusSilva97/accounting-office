using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class FiscalAutomationTests
{
    private static readonly DateTimeOffset Now = new(2062, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static (TeamMember Actor, FiscalRecurrence Rule, FiscalAutomationApproval Preparation) Prepare()
    {
        var actor = new TeamMember(Guid.NewGuid(), "admin@example.com", "Admin", TeamRole.Admin, Now);
        var rule = new FiscalRecurrence(actor, Guid.NewGuid(), new(2062, 1, 1), actor.Id, null, true, Now);
        return (actor, rule, new(rule, actor, null, FiscalAutomationDecision.Approved, null, null, "America/Sao_Paulo", "Conferido", Now));
    }
    [Fact]
    public void Authorization_is_separate_and_retries_are_bounded_without_impersonating_the_approver()
    {
        var (actor, rule, preparation) = Prepare();
        var authorization = new FiscalAutomationAuthorization(rule, preparation, actor, 1, 9, 0, 0, "Autorizado", Now);
        var policy = new FiscalAutomationPolicy(authorization, Now);
        Assert.Equal(FiscalAutomationAuthorization.PolicyName, authorization.Policy);
        Assert.Equal(preparation.Id, authorization.PreparationId);
        Assert.Equal(actor.Id, authorization.AuthorizedById);
        Assert.Equal("Assisted", rule.Mode);
        for (var i = 0; i < 3; i++)
        {
            var time = Now.AddMinutes(i * 10);
            var attempt = policy.Claim(rule.NextPeriod, time);
            Assert.True(policy.Owns(attempt));
            var failed = new FiscalAutomationRun(attempt, FiscalAutomationOutcome.TechnicalFailure, FiscalAutomationFailure.TechnicalFailure, null, time);
            Assert.Equal(FiscalAutomationRun.ExecutorName, failed.Executor);
            Assert.Equal(i + 1, attempt.Number);
            policy.Complete(attempt, failed.Outcome, failed.Failure, time, rule.Version, policy.NextDueAt);
            Assert.Equal(rule.NextPeriod, preparation.FirstPeriod);
        }
        Assert.Equal(FiscalAutomationStatus.Failed, policy.Status);
        Assert.Throws<DomainConflictException>(() => policy.Claim(rule.NextPeriod, Now.AddDays(1)));
        policy.Activate(authorization, Now);
        var claimed = policy.Claim(rule.NextPeriod, Now);
        var routine = new FiscalRoutine(actor.OfficeId, rule.ClientId, rule.NextPeriod);
        var run = new FiscalAutomationRun(claimed, FiscalAutomationOutcome.Created, FiscalAutomationFailure.None, routine, Now);
        rule.AdvanceAutomatically(run);
        policy.Complete(claimed, run.Outcome, run.Failure, Now, rule.Version, Now.AddMonths(1));
        Assert.True(rule.LastChangeWasAutomatic);
        Assert.Equal(actor.Id, rule.UpdatedById); // Last human, never attributed as the system executor.
        Assert.Equal(new DateOnly(2062, 2, 1), rule.NextPeriod);
        Assert.Equal(0, policy.Attempts);
        Assert.Throws<DomainConflictException>(() => rule.AdvanceAutomatically(run));
        policy.Pause(actor);
        Assert.False(policy.Owns(claimed));
        rule.Pause(actor, Now);
        Assert.False(rule.LastChangeWasAutomatic);
    }
    [Fact]
    public void Invalid_schedule_authorization_scope_and_success_receipts_are_rejected()
    {
        var (actor, rule, preparation) = Prepare();
        foreach (var args in new[] { (0, 9, 0, 0), (29, 9, 0, 0), (1, 24, 0, 0), (1, 9, 60, 0), (1, 9, 0, 3) })
            Assert.Throws<DomainValidationException>(() => new FiscalAutomationAuthorization(rule, preparation, actor,
                args.Item1, args.Item2, args.Item3, args.Item4, "Motivo", Now));
        Assert.Throws<DomainValidationException>(() => new FiscalAutomationAuthorization(rule, preparation, actor, 1, 9, 0, 0, "", Now));
        var other = new TeamMember(Guid.NewGuid(), "other@example.com", "Outro", TeamRole.Admin, Now);
        Assert.Throws<DomainAuthorizationException>(() => new FiscalAutomationAuthorization(rule, preparation, other, 1, 9, 0, 0, "Motivo", Now));
        var a = new FiscalAutomationAuthorization(rule, preparation, actor, 1, 9, 0, 0, "Motivo", Now);
        var policy = new FiscalAutomationPolicy(a, Now);
        Assert.Throws<DomainAuthorizationException>(() => policy.Pause(other));
        Assert.Throws<DomainConflictException>(() => policy.Claim(rule.NextPeriod, Now.AddMinutes(-1)));
        var attempt = policy.Claim(rule.NextPeriod, Now);
        Assert.Throws<DomainValidationException>(() => new FiscalAutomationRun(attempt, FiscalAutomationOutcome.Created, FiscalAutomationFailure.None, null, Now));
        Assert.Throws<DomainValidationException>(() => new FiscalAutomationRun(attempt, FiscalAutomationOutcome.Blocked, FiscalAutomationFailure.None, null, Now));
        policy.Pause(actor);
        Assert.Throws<DomainConflictException>(() => policy.Complete(attempt, FiscalAutomationOutcome.Blocked, FiscalAutomationFailure.ConfigurationChanged, Now, 1, Now));
        rule.Pause(actor, Now);
        Assert.Throws<DomainConflictException>(() => new FiscalAutomationAuthorization(rule, preparation, actor, 1, 9, 0, 0, "Motivo", Now));
    }
}
