using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Notifications;
using AccountingOffice.Domain.Routines;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class InternalNotificationTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 10, 18, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, InternalNotificationType.FiscalRoutineDueToday)]
    [InlineData(-1, InternalNotificationType.FiscalRoutineOverdue)]
    public void Fiscal_alert_captures_the_routine_deadline(int days, InternalNotificationType expected)
    {
        var today = new DateOnly(2026, 11, 30);
        var member = NewMember(Guid.NewGuid());
        var routine = new FiscalRoutine(member.OfficeId, Guid.NewGuid(), new DateOnly(2026, 10, 1));
        routine.Plan(member.Id, today.AddDays(days));
        var notification = InternalNotification.CreateFiscalDeadlineAlert(routine, member.Id, today, Now);
        Assert.Equal(expected, notification.Type);
        Assert.Equal(routine.Id, notification.ReferenceId);
        Assert.Equal(routine.ClientId, notification.ClientId);
        Assert.Equal(routine.Period, notification.FiscalPeriod);
        Assert.Equal(today.AddDays(days), notification.FiscalDueDate);
        routine.Plan(member.Id, today.AddDays(2));
        Assert.Equal(today.AddDays(days), notification.FiscalDueDate);
    }

    [Fact]
    public void Fiscal_alert_requires_an_open_eligible_deadline_and_the_assignee()
    {
        var today = new DateOnly(2026, 11, 30);
        var member = NewMember(Guid.NewGuid());
        var routine = new FiscalRoutine(member.OfficeId, Guid.NewGuid(), today.AddDays(-29));
        Assert.Throws<DomainValidationException>(() => InternalNotification.CreateFiscalDeadlineAlert(routine, member.Id, today, Now));
        routine.Plan(member.Id, today.AddDays(1));
        Assert.Throws<DomainValidationException>(() => InternalNotification.CreateFiscalDeadlineAlert(routine, member.Id, today, Now));
        routine.Plan(member.Id, today);
        Assert.Throws<DomainValidationException>(() => InternalNotification.CreateFiscalDeadlineAlert(routine, Guid.NewGuid(), today, Now));
        foreach (var step in Enum.GetValues<FiscalRoutineStep>())
            routine.Complete(step, false);
        Assert.Throws<DomainValidationException>(() => InternalNotification.CreateFiscalDeadlineAlert(routine, member.Id, today, Now));
    }

    [Theory]
    [InlineData(InternalNotificationType.FiscalRoutineDueToday)]
    [InlineData(InternalNotificationType.FiscalRoutineOverdue)]
    [InlineData(InternalNotificationType.FiscalUnassignedDueToday)]
    [InlineData(InternalNotificationType.FiscalUnassignedOverdue)]
    public void Generic_factory_requires_fiscal_metadata_for_deadline_alerts(InternalNotificationType type) =>
        Assert.Throws<DomainValidationException>(() =>
            InternalNotification.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), type, Guid.NewGuid(), Now));

    [Theory]
    [InlineData(0, InternalNotificationType.FiscalUnassignedDueToday)]
    [InlineData(-1, InternalNotificationType.FiscalUnassignedOverdue)]
    public void Unassigned_alert_is_directed_to_an_office_administrator(int days, InternalNotificationType expected)
    {
        var administrator = new TeamMember(Guid.NewGuid(), "admin@example.com", "Admin", TeamRole.Admin, Now);
        var today = new DateOnly(2026, 11, 30);
        var routine = new FiscalRoutine(administrator.OfficeId, Guid.NewGuid(), new DateOnly(2026, 10, 1));
        routine.Plan(null, today.AddDays(days));
        var notification = InternalNotification.CreateUnassignedFiscalDeadlineAlert(routine, administrator, today, Now);
        Assert.Equal(expected, notification.Type);
        Assert.Equal(administrator.Id, notification.RecipientId);
        Assert.Equal(routine.Id, notification.ReferenceId);
        Assert.Equal(routine.Period, notification.FiscalPeriod);
        Assert.Equal(today.AddDays(days), notification.FiscalDueDate);
        Assert.Null(routine.AssigneeId);
    }

    [Fact]
    public void Escalation_requires_an_active_administrator_from_the_same_office()
    {
        var administrator = new TeamMember(Guid.NewGuid(), "admin@example.com", "Admin", TeamRole.Admin, Now);
        var today = new DateOnly(2026, 11, 30);
        var routine = new FiscalRoutine(administrator.OfficeId, Guid.NewGuid(), new DateOnly(2026, 10, 1));
        routine.Plan(null, today);
        Assert.Throws<DomainAuthorizationException>(() =>
            InternalNotification.CreateUnassignedFiscalDeadlineAlert(routine, NewMember(administrator.OfficeId), today, Now));
        Assert.Throws<DomainAuthorizationException>(() =>
            InternalNotification.CreateUnassignedFiscalDeadlineAlert(routine,
                new TeamMember(Guid.NewGuid(), "foreign@example.com", "Outro admin", TeamRole.Admin, Now), today, Now));
        administrator.ChangeAccess(administrator, TeamRole.Admin, false, Now);
        Assert.Throws<DomainAuthorizationException>(() =>
            InternalNotification.CreateUnassignedFiscalDeadlineAlert(routine, administrator, today, Now));
    }

    [Fact]
    public void Intended_recipient_can_mark_notification_as_read_only_once()
    {
        var officeId = Guid.NewGuid();
        var member = NewMember(officeId);
        var notification = InternalNotification.Create(
            officeId,
            member.Id,
            Guid.NewGuid(),
            InternalNotificationType.ServiceRequestOpened,
            Guid.NewGuid(),
            Now);

        Assert.True(notification.IsUnread);
        Assert.True(notification.MarkRead(member, Now.AddMinutes(5)));
        Assert.False(notification.IsUnread);
        Assert.Equal(Now.AddMinutes(5), notification.ReadAt);
        Assert.False(notification.MarkRead(member, Now.AddMinutes(10)));
        Assert.Equal(Now.AddMinutes(5), notification.ReadAt);
    }

    [Fact]
    public void Another_member_cannot_mark_notification_as_read()
    {
        var officeId = Guid.NewGuid();
        var recipient = NewMember(officeId);
        var otherMember = NewMember(officeId);
        var notification = InternalNotification.Create(
            officeId,
            recipient.Id,
            Guid.NewGuid(),
            InternalNotificationType.DocumentUploaded,
            Guid.NewGuid(),
            Now);

        Assert.Throws<DomainAuthorizationException>(
            () => notification.MarkRead(otherMember, Now.AddMinutes(1)));
        Assert.True(notification.IsUnread);
    }

    [Fact]
    public void Member_from_another_office_cannot_mark_notification_as_read()
    {
        var recipient = NewMember(Guid.NewGuid());
        var notification = InternalNotification.Create(
            recipient.OfficeId,
            recipient.Id,
            Guid.NewGuid(),
            InternalNotificationType.ClientCommentAdded,
            Guid.NewGuid(),
            Now);

        Assert.Throws<DomainAuthorizationException>(
            () => notification.MarkRead(NewMember(Guid.NewGuid()), Now.AddMinutes(1)));
        Assert.True(notification.IsUnread);
    }

    private static TeamMember NewMember(Guid officeId) =>
        new(
            officeId,
            $"{Guid.NewGuid():N}@example.com",
            "Usuário de teste",
            TeamRole.Accountant,
            Now);
}
