using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Common;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class AppointmentReceptionTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Member = Guid.NewGuid();
    private static Appointment Create(bool confirmed = true)
    {
        var item = new Appointment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Now.AddHours(1), Now);
        if (confirmed) item.Confirm(Member, Now);
        return item;
    }

    [Theory]
    [InlineData(-11, false)]
    [InlineData(-10, true)]
    [InlineData(-1, true)]
    [InlineData(0, true)]
    [InlineData(29, true)]
    [InlineData(30, false)]
    public void Arrival_obeys_the_confirmed_window(int minutes, bool allowed)
    {
        var item = Create();
        var at = item.StartsAt.AddMinutes(minutes);
        if (allowed)
        {
            Assert.True(item.Arrive(item.RequestedById, at));
            Assert.Equal(at, item.ArrivedAt);
            Assert.False(item.Arrive(item.RequestedById, at));
            Assert.Equal(AppointmentReceptionState.Waiting, item.ReceptionAt(at));
        }
        else
        {
            Assert.Throws<DomainValidationException>(() => item.Arrive(item.RequestedById, at));
            Assert.Null(item.ArrivedAt);
        }
    }

    [Fact]
    public void Admission_requires_arrival_assignee_and_start_time_and_finish_cannot_reopen()
    {
        var item = Create();
        Assert.Equal(AppointmentReceptionState.TooEarly, item.ReceptionAt(Now));
        Assert.Throws<DomainAuthorizationException>(() => item.Arrive(Guid.NewGuid(), item.StartsAt));
        Assert.Throws<DomainValidationException>(() => item.Admit(Member, item.StartsAt));
        Assert.Throws<DomainValidationException>(() => item.Finish(Member, item.StartsAt));
        Assert.Equal(AppointmentReceptionState.Ready, item.ReceptionAt(item.StartsAt.AddMinutes(-10)));
        item.Arrive(item.RequestedById, item.StartsAt.AddMinutes(-10));
        Assert.Throws<DomainAuthorizationException>(() => item.Admit(Guid.NewGuid(), item.StartsAt));
        Assert.Throws<DomainValidationException>(() => item.Admit(Member, item.StartsAt.AddTicks(-1)));
        Assert.True(item.Admit(Member, item.StartsAt));
        Assert.False(item.Admit(Member, item.StartsAt.AddMinutes(1)));
        Assert.Equal(Member, item.AdmittedById);
        Assert.Equal(item.StartsAt, item.AdmittedAt);
        Assert.Equal(AppointmentReceptionState.InProgress, item.ReceptionAt(item.StartsAt));
        Assert.Throws<DomainValidationException>(() => item.Cancel(item.RequestedById, AppointmentActorKind.ClientContact, Now));
        Assert.Throws<DomainAuthorizationException>(() => item.Finish(Guid.NewGuid(), item.StartsAt));
        Assert.Throws<DomainValidationException>(() => item.Finish(Member, item.StartsAt.AddTicks(-1)));
        Assert.True(item.Finish(Member, item.StartsAt.AddMinutes(5)));
        Assert.False(item.Finish(Member, item.EndsAt.AddHours(1)));
        Assert.Equal(Member, item.FinishedById);
        Assert.Equal(item.StartsAt.AddMinutes(5), item.FinishedAt);
        Assert.Equal(AppointmentReceptionState.Finished, item.ReceptionAt(item.EndsAt.AddDays(1)));
        Assert.Throws<DomainValidationException>(() => item.Arrive(item.RequestedById, item.StartsAt.AddMinutes(6)));
        Assert.Throws<DomainValidationException>(() => item.Admit(Member, item.StartsAt.AddMinutes(6)));
    }

    [Fact]
    public void Cancelled_pending_or_expired_reception_does_not_allow_admission()
    {
        var pending = Create(false);
        Assert.Equal(AppointmentReceptionState.NotConfirmed, pending.ReceptionAt(pending.StartsAt));
        Assert.Throws<DomainValidationException>(() => pending.Arrive(pending.RequestedById, pending.StartsAt));
        var cancelled = Create();
        cancelled.Arrive(cancelled.RequestedById, cancelled.StartsAt.AddMinutes(-5));
        cancelled.Cancel(cancelled.RequestedById, AppointmentActorKind.ClientContact, cancelled.StartsAt.AddMinutes(-4));
        Assert.Equal(AppointmentReceptionState.Cancelled, cancelled.ReceptionAt(cancelled.StartsAt));
        Assert.Throws<DomainValidationException>(() => cancelled.Arrive(cancelled.RequestedById, cancelled.StartsAt));
        Assert.Throws<DomainValidationException>(() => cancelled.Admit(Member, cancelled.StartsAt));
        var expired = Create();
        expired.Arrive(expired.RequestedById, expired.StartsAt);
        Assert.Equal(AppointmentReceptionState.Expired, expired.ReceptionAt(expired.EndsAt));
        Assert.Throws<DomainValidationException>(() => expired.Admit(Member, expired.EndsAt));
        var started = Create();
        started.Arrive(started.RequestedById, started.StartsAt.AddMinutes(5));
        Assert.Throws<DomainValidationException>(() => started.Admit(Member, started.StartsAt.AddMinutes(1)));
        started.Admit(Member, started.StartsAt.AddMinutes(5));
        Assert.True(started.Finish(Member, started.EndsAt.AddMinutes(5)));
    }

    [Fact]
    public void Reception_history_preserves_the_contact_and_designated_member()
    {
        var item = Create();
        item.Arrive(item.RequestedById, item.StartsAt);
        var arrived = new AppointmentActivity(item, item.RequestedById, AppointmentActorKind.ClientContact,
            AppointmentActivityType.Arrived, item.StartsAt);
        Assert.Equal(item.RequestedById, arrived.ContactId);
        Assert.Null(arrived.MemberId);
        Assert.Throws<DomainValidationException>(() => new AppointmentActivity(item, Member, AppointmentActorKind.OfficeMember,
            AppointmentActivityType.Arrived, item.StartsAt));
        item.Admit(Member, item.StartsAt);
        var admitted = new AppointmentActivity(item, Member, AppointmentActorKind.OfficeMember,
            AppointmentActivityType.Admitted, item.StartsAt);
        Assert.Equal(Member, admitted.MemberId);
        Assert.Throws<DomainValidationException>(() => new AppointmentActivity(item, Guid.NewGuid(), AppointmentActorKind.OfficeMember,
            AppointmentActivityType.Admitted, item.StartsAt));
        item.Finish(Member, item.StartsAt.AddMinutes(1));
        var finished = new AppointmentActivity(item, Member, AppointmentActorKind.OfficeMember,
            AppointmentActivityType.Finished, item.StartsAt.AddMinutes(1));
        Assert.Equal(Member, finished.MemberId);
        Assert.Throws<DomainValidationException>(() => new AppointmentActivity(item, item.RequestedById, AppointmentActorKind.ClientContact,
            AppointmentActivityType.Finished, item.StartsAt.AddMinutes(1)));
    }
}
