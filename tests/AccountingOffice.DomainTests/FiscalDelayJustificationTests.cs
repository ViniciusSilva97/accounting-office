using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Routines;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class FiscalDelayJustificationTests
{
    private static readonly DateOnly Today = new(2026, 11, 30);
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 1, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Justification_captures_deadline_and_author_without_advancing_the_routine()
    {
        var routine = Create();
        var actorId = Guid.NewGuid();
        routine.Plan(actorId, Today.AddDays(-1));
        routine.Complete(FiscalRoutineStep.ReviewDocuments, false);
        var itemId = Guid.NewGuid();
        var item = routine.JustifyDelay(itemId, actorId, "  Aguardando documento.  ", Today, Now);

        Assert.Equal(itemId, item.Id);
        Assert.Equal(routine.Id, item.RoutineId);
        Assert.Equal(actorId, item.RecordedById);
        Assert.Equal("Aguardando documento.", item.Reason);
        Assert.Equal(Today.AddDays(-1), item.DueDate);
        Assert.Equal(Now, item.RecordedAt);
        Assert.Equal(1, routine.CompletedSteps);
        Assert.Equal(actorId, routine.AssigneeId);
        routine.Plan(actorId, Today.AddDays(2));
        Assert.Equal(Today.AddDays(-1), item.DueDate);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(1)]
    public void Routine_must_have_a_deadline_before_the_office_local_day(int? offset)
    {
        var routine = Create();
        routine.Plan(null, offset.HasValue ? Today.AddDays(offset.Value) : null);
        Assert.Throws<DomainValidationException>(() =>
            routine.JustifyDelay(Guid.NewGuid(), Guid.NewGuid(), "Motivo", Today, Now));
    }

    [Fact]
    public void Completed_routine_rejects_a_new_justification()
    {
        var routine = Create();
        routine.Plan(null, Today.AddDays(-1));
        foreach (var step in Enum.GetValues<FiscalRoutineStep>())
            routine.Complete(step, false);
        Assert.Throws<DomainValidationException>(() =>
            routine.JustifyDelay(Guid.NewGuid(), Guid.NewGuid(), "Motivo", Today, Now));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Reason_is_required(string? reason)
    {
        var routine = Create();
        routine.Plan(null, Today.AddDays(-1));
        Assert.Throws<DomainValidationException>(() =>
            routine.JustifyDelay(Guid.NewGuid(), Guid.NewGuid(), reason, Today, Now));
    }

    [Fact]
    public void Reason_has_a_limit_and_identifiers_are_required()
    {
        var routine = Create();
        routine.Plan(null, Today.AddDays(-1));
        Assert.Equal(FiscalDelayJustification.MaxReasonLength,
            routine.JustifyDelay(Guid.NewGuid(), Guid.NewGuid(),
                new string('a', FiscalDelayJustification.MaxReasonLength), Today, Now).Reason.Length);
        Assert.Throws<DomainValidationException>(() => routine.JustifyDelay(Guid.NewGuid(), Guid.NewGuid(),
            new string('a', FiscalDelayJustification.MaxReasonLength + 1), Today, Now));
        Assert.Throws<DomainValidationException>(() =>
            routine.JustifyDelay(Guid.Empty, Guid.NewGuid(), "Motivo", Today, Now));
        Assert.Throws<DomainValidationException>(() =>
            routine.JustifyDelay(Guid.NewGuid(), Guid.Empty, "Motivo", Today, Now));
    }

    private static FiscalRoutine Create() => new(Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 11, 1));
}
