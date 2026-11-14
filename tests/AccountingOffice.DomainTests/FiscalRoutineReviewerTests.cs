using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Routines;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class FiscalRoutineReviewerTests
{
    [Fact]
    public void Reviewer_is_optional_and_changes_are_idempotent()
    {
        var routine = Create();
        var reviewer = Guid.NewGuid();
        Assert.Null(routine.ReviewerId);
        Assert.False(routine.AssignReviewer(null));
        Assert.True(routine.AssignReviewer(reviewer));
        Assert.False(routine.AssignReviewer(reviewer));
        Assert.True(routine.AssignReviewer(null));
        Assert.Equal(0, routine.CompletedSteps);
        Assert.Null(routine.AssigneeId);
        Assert.Null(routine.DueDate);
    }

    [Fact]
    public void Assignee_and_reviewer_must_remain_different_in_both_planning_directions()
    {
        var routine = Create();
        var assignee = Guid.NewGuid();
        var reviewer = Guid.NewGuid();
        routine.Plan(assignee, new DateOnly(2026, 12, 20));
        Assert.Throws<DomainValidationException>(() => routine.AssignReviewer(assignee));
        Assert.Throws<DomainValidationException>(() => routine.AssignReviewer(Guid.Empty));
        routine.AssignReviewer(reviewer);
        Assert.Throws<DomainValidationException>(() => routine.Plan(reviewer, null));
        Assert.Equal(assignee, routine.AssigneeId);
        Assert.Equal(new DateOnly(2026, 12, 20), routine.DueDate);
        Assert.Equal(reviewer, routine.ReviewerId);
    }

    [Fact]
    public void Only_designated_reviewer_can_release_and_earlier_steps_remain_available()
    {
        var routine = Create();
        var reviewer = Guid.NewGuid();
        var actor = Guid.NewGuid();
        routine.AssignReviewer(reviewer);
        Assert.Throws<DomainValidationException>(() => routine.Complete(FiscalRoutineStep.ReleaseForExternalProcessing, false, reviewer));
        Assert.True(routine.Complete(FiscalRoutineStep.ReviewDocuments, false, actor));
        Assert.True(routine.Complete(FiscalRoutineStep.ResolvePendingItems, false, actor));
        Assert.Throws<DomainAuthorizationException>(() => routine.Complete(FiscalRoutineStep.ReleaseForExternalProcessing, false, actor));
        Assert.Throws<DomainAuthorizationException>(() => routine.Complete(FiscalRoutineStep.ReleaseForExternalProcessing, false));
        Assert.Equal(2, routine.CompletedSteps);
        Assert.Throws<DomainValidationException>(() => routine.Complete(FiscalRoutineStep.ReleaseForExternalProcessing, true, reviewer));
        Assert.True(routine.Complete(FiscalRoutineStep.ReleaseForExternalProcessing, false, reviewer));
        Assert.False(routine.Complete(FiscalRoutineStep.ReleaseForExternalProcessing, false, reviewer));
        Assert.True(routine.IsComplete);
        Assert.False(routine.AssignReviewer(reviewer));
        Assert.Throws<DomainValidationException>(() => routine.AssignReviewer(null));
        Assert.Throws<DomainValidationException>(() => routine.AssignReviewer(actor));
    }

    [Fact]
    public void Removing_or_replacing_reviewer_before_release_uses_the_new_configuration()
    {
        var routine = Create();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        routine.AssignReviewer(first);
        routine.Complete(FiscalRoutineStep.ReviewDocuments, false);
        routine.Complete(FiscalRoutineStep.ResolvePendingItems, false);
        routine.AssignReviewer(second);
        Assert.Throws<DomainAuthorizationException>(() => routine.Complete(FiscalRoutineStep.ReleaseForExternalProcessing, false, first));
        routine.AssignReviewer(null);
        Assert.True(routine.Complete(FiscalRoutineStep.ReleaseForExternalProcessing, false, first));
    }

    private static FiscalRoutine Create() => new(Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 11, 1));
}

