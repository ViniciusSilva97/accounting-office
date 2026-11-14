using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Common;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class AppointmentTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);
    private static Appointment Create(DateTimeOffset? start = null) => new(Guid.NewGuid(), Guid.NewGuid(),
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), start ?? Now.AddDays(1), Now);

    [Fact]
    public void Request_is_a_fixed_duration_proposal_with_stable_identity_and_utc_times()
    {
        var start = new DateTimeOffset(2026, 11, 16, 10, 0, 0, TimeSpan.FromHours(-3));
        var item = Create(start);
        Assert.Equal(AppointmentStatus.Pending, item.Status);
        Assert.Null(item.AssigneeId);
        Assert.Equal(TimeSpan.Zero, item.StartsAt.Offset);
        Assert.Equal(start, item.StartsAt);
        Assert.Equal(TimeSpan.FromMinutes(30), item.EndsAt - item.StartsAt);
        Assert.True(item.Matches(item.OfficeId, item.ClientId, item.RequestedById, item.ConversationId, start));
        Assert.False(item.Matches(item.OfficeId, item.ClientId, item.RequestedById, Guid.NewGuid(), start));
        Assert.False(item.Matches(item.OfficeId, item.ClientId, item.RequestedById, item.ConversationId, start.AddMinutes(1)));
        var fractional = Create(start.AddTicks(1));
        Assert.True(fractional.Matches(fractional.OfficeId, fractional.ClientId, fractional.RequestedById,
            fractional.ConversationId, start.AddTicks(1)));
    }

    [Fact]
    public void Invalid_identifiers_and_time_limits_are_rejected()
    {
        Assert.Throws<DomainValidationException>(() => new Appointment(Guid.Empty, Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), Now.AddDays(1), Now));
        Assert.Throws<DomainValidationException>(() => Create(Now));
        Assert.Throws<DomainValidationException>(() => Create(Now.AddDays(-1)));
        Assert.Throws<DomainValidationException>(() => Create(Now.AddDays(90).AddTicks(1)));
        Assert.Equal(Now.AddDays(90), Create(Now.AddDays(90)).StartsAt);
    }

    [Fact]
    public void Activity_keeps_the_actual_contact_or_member_and_matches_the_transition()
    {
        var item = Create();
        var requested = new AppointmentActivity(item, item.RequestedById, AppointmentActorKind.ClientContact,
            AppointmentActivityType.Requested, Now);
        Assert.Equal(item.RequestedById, requested.ContactId);
        Assert.Null(requested.MemberId);
        Assert.Equal(item.Id, requested.AppointmentId);
        Assert.Equal(AppointmentActorKind.ClientContact, requested.ActorKind);
        Assert.Equal(item.RequestedById, requested.ActorId);
        Assert.Equal(Now, requested.OccurredAt);
        Assert.Throws<DomainAuthorizationException>(() => new AppointmentActivity(item, Guid.NewGuid(),
            AppointmentActorKind.ClientContact, AppointmentActivityType.Requested, Now));
        Assert.Throws<DomainValidationException>(() => new AppointmentActivity(item, Guid.Empty,
            AppointmentActorKind.OfficeMember, AppointmentActivityType.Confirmed, Now));
        var member = Guid.NewGuid();
        Assert.Throws<DomainValidationException>(() => new AppointmentActivity(item, member,
            AppointmentActorKind.OfficeMember, AppointmentActivityType.Confirmed, Now));
        item.Confirm(member, Now);
        var confirmed = new AppointmentActivity(item, member, AppointmentActorKind.OfficeMember,
            AppointmentActivityType.Confirmed, Now);
        Assert.Equal(member, confirmed.MemberId);
        Assert.Null(confirmed.ContactId);
        Assert.Equal(member, confirmed.ActorId);
        Assert.Equal(AppointmentActorKind.OfficeMember, confirmed.ActorKind);
    }

    [Fact]
    public void Confirmation_is_idempotent_and_preserves_the_responsible_member()
    {
        var item = Create();
        var member = Guid.NewGuid();
        Assert.Throws<DomainValidationException>(() => item.Confirm(Guid.Empty, Now));
        Assert.True(item.Confirm(member, Now));
        Assert.False(item.Confirm(member, Now.AddDays(2)));
        Assert.Equal(member, item.AssigneeId);
        Assert.Equal(member, item.ConfirmedById);
        Assert.Equal(Now, item.ConfirmedAt);
        Assert.Throws<DomainConflictException>(() => item.Confirm(Guid.NewGuid(), Now));
        Assert.Throws<DomainValidationException>(() => Create().Confirm(member, Now.AddDays(1)));
    }

    [Fact]
    public void Only_requesting_contact_or_office_can_cancel_and_cancelled_request_cannot_reopen()
    {
        var item = Create();
        var member = Guid.NewGuid();
        item.Confirm(member, Now);
        Assert.Throws<DomainValidationException>(() => item.Cancel(Guid.Empty, AppointmentActorKind.OfficeMember, Now));
        Assert.Throws<DomainValidationException>(() => item.Cancel(member, (AppointmentActorKind)55, Now));
        Assert.Throws<DomainAuthorizationException>(() => item.Cancel(Guid.NewGuid(), AppointmentActorKind.ClientContact, Now));
        Assert.True(item.Cancel(item.RequestedById, AppointmentActorKind.ClientContact, Now));
        Assert.False(item.Cancel(item.RequestedById, AppointmentActorKind.ClientContact, Now.AddDays(2)));
        Assert.Equal(AppointmentStatus.Cancelled, item.Status);
        Assert.Equal(member, item.AssigneeId);
        Assert.Equal(Now, item.ConfirmedAt);
        Assert.Equal(item.RequestedById, item.CancelledById);
        Assert.Equal(AppointmentActorKind.ClientContact, item.CancelledByKind);
        Assert.Throws<DomainValidationException>(() => item.Confirm(member, Now));
        var pending = Create();
        Assert.True(pending.Cancel(member, AppointmentActorKind.OfficeMember, Now));
        Assert.Null(pending.ConfirmedAt);
        Assert.Throws<DomainValidationException>(() => Create().Cancel(member, AppointmentActorKind.OfficeMember, Now.AddDays(1)));
    }
}
