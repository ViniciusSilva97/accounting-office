using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class FiscalRecurrenceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 19, 12, 0, 0, TimeSpan.Zero);
    private static TeamMember Admin() => new(Guid.NewGuid(), "admin@example.com", "Admin", TeamRole.Admin, Now);

    [Fact]
    public void Configuration_pause_resume_and_month_cursor_preserve_assisted_authorization()
    {
        var actor = Admin();
        var clientId = Guid.NewGuid();
        var rule = new FiscalRecurrence(actor, clientId, new(2050, 1, 1), actor.Id, null, false, Now);
        Assert.Equal("Assisted", rule.Mode);
        Assert.Equal(1, rule.Version);
        Assert.Equal(FiscalRecurrenceStatus.Paused, rule.Status);
        Assert.False(rule.Pause(actor, Now));
        rule.Configure(actor, rule.NextPeriod, actor.Id, null, true, null, Now);
        Assert.Equal(2, rule.Version);
        var routine = new FiscalRoutine(actor.OfficeId, clientId, rule.NextPeriod);
        var run = new FiscalRecurrenceRun(rule, actor, FiscalRecurrenceOutcome.Created, FiscalRecurrenceFailure.None, routine, Now);
        Assert.Equal(2, run.ControlVersion);
        Assert.Equal(actor.Id, run.ExecutedById);
        Assert.Equal(actor.Id, run.ResponsibleId);
        Assert.Equal(routine.Id, run.RoutineId);
        Assert.Equal(Now, run.RecordedAt);
        rule.Complete(run, actor, Now.AddSeconds(1));
        Assert.Equal(new DateOnly(2050, 2, 1), rule.NextPeriod);
        Assert.Equal(3, rule.Version);
        Assert.Throws<DomainConflictException>(() => rule.Complete(run, actor, Now));
        Assert.True(rule.Pause(actor, Now));
        Assert.Equal(new DateOnly(2050, 2, 1), rule.NextPeriod);
        Assert.Throws<DomainValidationException>(() => rule.Configure(actor, new(2050, 3, 1), actor.Id, null, true, null, Now));
        rule.Configure(actor, new(2050, 3, 1), actor.Id, null, true, "Competência conferida separadamente", Now);
        Assert.Equal(FiscalRecurrenceStatus.Active, rule.Status);
        Assert.Equal("Assisted", rule.Mode);
    }

    [Fact]
    public void Blocked_receipt_requires_review_without_advancing_and_success_requires_matching_routine()
    {
        var actor = Admin();
        var rule = new FiscalRecurrence(actor, Guid.NewGuid(), new(2050, 1, 1), actor.Id, null, true, Now);
        Assert.Throws<DomainValidationException>(() => new FiscalRecurrenceRun(rule, actor,
            FiscalRecurrenceOutcome.Created, FiscalRecurrenceFailure.None, null, Now));
        Assert.Throws<DomainValidationException>(() => new FiscalRecurrenceRun(rule, actor,
            FiscalRecurrenceOutcome.Existing, FiscalRecurrenceFailure.None,
            new FiscalRoutine(actor.OfficeId, Guid.NewGuid(), rule.NextPeriod), Now));
        Assert.Throws<DomainValidationException>(() => new FiscalRecurrenceRun(rule, actor,
            (FiscalRecurrenceOutcome)99, FiscalRecurrenceFailure.None, null, Now));
        Assert.Throws<DomainValidationException>(() => new FiscalRecurrenceRun(rule, actor,
            FiscalRecurrenceOutcome.Blocked, FiscalRecurrenceFailure.None, null, Now));
        var blocked = new FiscalRecurrenceRun(rule, actor, FiscalRecurrenceOutcome.Blocked,
            FiscalRecurrenceFailure.ResponsibleUnavailable, null, Now);
        rule.Complete(blocked, actor, Now);
        Assert.Equal(new DateOnly(2050, 1, 1), rule.NextPeriod);
        Assert.Equal(FiscalRecurrenceStatus.NeedsReview, rule.Status);
        Assert.Equal(FiscalRecurrenceFailure.ResponsibleUnavailable, rule.Failure);
        Assert.Throws<DomainValidationException>(() => new FiscalRecurrenceRun(rule, actor,
            FiscalRecurrenceOutcome.Blocked, FiscalRecurrenceFailure.ModelChanged, null, Now));
    }

    [Theory]
    [InlineData(TeamRole.Analyst)]
    [InlineData(TeamRole.Accountant)]
    [InlineData(TeamRole.Viewer)]
    public void Only_administrators_can_configure_assisted_recurrence(TeamRole role)
    {
        var actor = new TeamMember(Guid.NewGuid(), "member@example.com", "Membro", role, Now);
        Assert.Throws<DomainAuthorizationException>(() => new FiscalRecurrence(actor, Guid.NewGuid(),
            new(2050, 1, 1), actor.Id, null, true, Now));
    }

    [Fact]
    public void Invalid_identifiers_periods_reason_and_cross_office_changes_are_rejected()
    {
        var actor = Admin();
        Assert.Throws<DomainValidationException>(() => new FiscalRecurrence(actor, Guid.Empty, new(2050, 1, 1), actor.Id, null, true, Now));
        foreach (var period in new[] { DateOnly.MinValue, new DateOnly(2050, 1, 2), new DateOnly(9999, 1, 1) })
            Assert.Throws<DomainValidationException>(() => FiscalRecurrence.ValidateConfiguration(period, actor.Id, null, null, null));
        Assert.Throws<DomainValidationException>(() => FiscalRecurrence.ValidateConfiguration(new(2050, 1, 1), Guid.Empty, null, null, null));
        Assert.Throws<DomainValidationException>(() => FiscalRecurrence.ValidateConfiguration(new(2050, 1, 1), actor.Id, Guid.Empty, null, null));
        Assert.Throws<DomainValidationException>(() => FiscalRecurrence.ValidateConfiguration(new(2050, 1, 1), actor.Id, null, new string('a', 501), null));
        Assert.Equal("Motivo", FiscalRecurrence.ValidateConfiguration(new(2050, 2, 1), actor.Id, null, " Motivo ", new(2050, 1, 1)));
        var rule = new FiscalRecurrence(actor, Guid.NewGuid(), new(2050, 1, 1), actor.Id, null, true, Now);
        Assert.Throws<DomainAuthorizationException>(() => rule.Pause(Admin(), Now));
        Assert.Throws<DomainAuthorizationException>(() => new FiscalRecurrenceRun(rule, Admin(),
            FiscalRecurrenceOutcome.Blocked, FiscalRecurrenceFailure.ModelChanged, null, Now));
    }
}
