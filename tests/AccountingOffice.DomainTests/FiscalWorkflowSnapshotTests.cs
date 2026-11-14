using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Routines;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class FiscalWorkflowSnapshotTests
{
    [Fact]
    public void Routine_uses_its_frozen_order_and_cannot_expose_a_mutable_array()
    {
        var routine = new FiscalRoutine(Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 11, 1));
        Assert.Equal(1, routine.WorkflowVersion);
        Assert.Equal(3, routine.TotalSteps);
        Assert.Equal(new[] { FiscalRoutineStep.ReviewDocuments, FiscalRoutineStep.ResolvePendingItems,
            FiscalRoutineStep.ReleaseForExternalProcessing }, routine.Steps);
        var exposed = Assert.IsAssignableFrom<IList<FiscalRoutineStep>>(routine.Steps);
        Assert.Throws<NotSupportedException>(() => exposed[0] = FiscalRoutineStep.ReleaseForExternalProcessing);
        Assert.Throws<DomainValidationException>(() => routine.Complete((FiscalRoutineStep)42, false));
        Assert.Throws<DomainValidationException>(() => routine.Complete(FiscalRoutineStep.ResolvePendingItems, false));
        Assert.Equal(0, routine.CompletedSteps);
        Assert.True(routine.Complete(FiscalRoutineStep.ReviewDocuments, false));
        Assert.False(routine.Complete(FiscalRoutineStep.ReviewDocuments, false));
        Assert.Throws<DomainValidationException>(() => routine.Complete(FiscalRoutineStep.ResolvePendingItems, true));
        Assert.True(routine.Complete(FiscalRoutineStep.ResolvePendingItems, false));
        Assert.False(routine.IsComplete);
        Assert.True(routine.Complete(FiscalRoutineStep.ReleaseForExternalProcessing, false));
        Assert.True(routine.IsComplete);
        Assert.Equal(routine.TotalSteps, routine.CompletedSteps);
    }
}
