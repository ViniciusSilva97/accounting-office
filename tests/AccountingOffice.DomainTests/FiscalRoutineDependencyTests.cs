using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Routines;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class FiscalRoutineDependencyTests
{
    [Fact]
    public void Earlier_period_and_identity_are_required_and_reasons_are_bounded()
    {
        var period = new DateOnly(2026, 11, 1); var id = Guid.NewGuid();
        FiscalRoutineDependency Create(DateOnly earlier, string reason = " Conciliação anterior ", Guid? target = null) =>
            new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), target ?? id, period, Guid.NewGuid(), earlier,
                Guid.NewGuid(), reason, DateTimeOffset.UtcNow);
        Assert.Throws<DomainValidationException>(() => Create(period));
        Assert.Throws<DomainValidationException>(() => Create(period.AddMonths(1)));
        Assert.Throws<DomainValidationException>(() => Create(period.AddDays(-1)));
        Assert.Throws<DomainValidationException>(() => Create(period.AddMonths(-1), " "));
        Assert.Throws<DomainValidationException>(() => Create(period.AddMonths(-1), new string('x', 1001)));
        Assert.Throws<DomainValidationException>(() => Create(period.AddMonths(-1), target: Guid.Empty));
        Assert.Equal("Conciliação anterior", Create(period.AddMonths(-1)).Reason);
    }

    [Fact]
    public void Cancellation_is_a_single_justified_marker_and_retry_does_not_rewrite_it()
    {
        var actor = Guid.NewGuid(); var now = DateTimeOffset.UtcNow;
        var link = new FiscalRoutineDependency(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            new(2026, 11, 1), Guid.NewGuid(), new(2026, 10, 1), actor, "Conferência", now);
        Assert.Throws<DomainValidationException>(() => link.Cancel(Guid.Empty, "Motivo", now));
        Assert.Throws<DomainValidationException>(() => link.Cancel(actor, " ", now));
        Assert.Null(link.CancelledAt);
        Assert.True(link.Cancel(actor, " Justificado ", now));
        Assert.False(link.Cancel(actor, "Justificado", now.AddHours(1)));
        Assert.Equal(now, link.CancelledAt);
        Assert.Throws<DomainConflictException>(() => link.Cancel(actor, "Outro motivo", now));
        Assert.Equal("Justificado", link.CancellationReason);
    }
}
