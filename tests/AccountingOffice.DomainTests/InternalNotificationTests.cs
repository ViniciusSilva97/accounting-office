using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Notifications;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class InternalNotificationTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 10, 18, 12, 0, 0, TimeSpan.Zero);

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

