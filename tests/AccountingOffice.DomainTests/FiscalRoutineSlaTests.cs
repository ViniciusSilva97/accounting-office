using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Routines;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class FiscalRoutineSlaTests
{
    private static readonly DateTimeOffset Due = new(2075, 1, 10, 17, 0, 0, TimeSpan.Zero);
    private static FiscalRoutineSla Create(Guid? actor = null) => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
        actor ?? Guid.NewGuid(), Due, "America/Sao_Paulo", "Compromisso", Due.AddDays(-1));
    [Fact]
    public void Sla_boundary_is_inclusive_and_release_result_does_not_drift_with_clock()
    {
        var met = Create(); var actor = Guid.NewGuid();
        Assert.Equal(FiscalSlaStatus.Tracking, met.Status(Due));
        Assert.Equal(FiscalSlaStatus.Overdue, met.Status(Due.AddTicks(1)));
        Assert.True(met.Release(actor, Due)); Assert.Equal(FiscalSlaStatus.Met, met.Status(Due.AddYears(1)));
        Assert.False(met.Release(actor, Due.AddHours(1))); Assert.Equal(Due, met.ReleasedAt); Assert.Equal(2, met.Version);
        Assert.Throws<DomainConflictException>(() => met.Plan(actor, Due.AddHours(1), "UTC", "Alteração", Due));
        Assert.Throws<DomainConflictException>(() => met.Cancel(actor, "Alteração", Due));
        var late = Create(); Assert.True(late.Release(actor, Due.AddTicks(1)));
        Assert.Equal(FiscalSlaStatus.Breached, late.Status(Due.AddYears(-1)));
    }
    [Fact]
    public void Sla_cancellation_reactivation_and_noop_preserve_controlled_versions()
    {
        var actor = Guid.NewGuid(); var item = Create(actor);
        Assert.False(item.Plan(actor, Due, "America/Sao_Paulo", "Mesmo prazo", Due));
        Assert.Equal(1, item.Version); Assert.True(item.Cancel(actor, " Dispensa ", Due));
        Assert.False(item.Cancel(actor, "Dispensa", Due.AddDays(1)));
        Assert.Throws<DomainConflictException>(() => item.Cancel(actor, "Motivo diferente", Due));
        Assert.Equal(FiscalSlaStatus.Cancelled, item.Status(Due.AddYears(1))); Assert.False(item.Release(actor, Due));
        Assert.True(item.Plan(actor, Due.AddHours(1), "UTC", "Retomada", Due));
        Assert.Equal(3, item.Version); Assert.False(item.IsCancelled); Assert.Equal("Retomada", item.Reason);
    }
    [Fact]
    public void Sla_invalid_identity_reason_and_deadline_cannot_mutate_result()
    {
        Assert.Throws<DomainValidationException>(() => Create(Guid.Empty));
        var item = Create(); var actor = Guid.NewGuid();
        Assert.Throws<DomainValidationException>(() => item.Plan(actor, Due.ToOffset(TimeSpan.FromHours(1)), "UTC", "Motivo", Due));
        Assert.Throws<DomainValidationException>(() => item.Plan(actor, Due, "", "Motivo", Due));
        Assert.Throws<DomainValidationException>(() => item.Plan(actor, Due, "UTC", new string('x',1001), Due));
        Assert.Throws<DomainValidationException>(() => item.Cancel(Guid.Empty, "Motivo", Due));
        Assert.Throws<DomainValidationException>(() => item.Cancel(actor, " ", Due));
        Assert.Throws<DomainValidationException>(() => item.Release(Guid.Empty, Due));
        Assert.Null(item.ReleasedAt); Assert.Equal(1, item.Version); Assert.False(item.IsCancelled);
    }
}
