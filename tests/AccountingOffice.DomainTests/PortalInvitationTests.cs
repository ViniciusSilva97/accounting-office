using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class PortalInvitationTests
{
    private static readonly Guid OfficeId =
        Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly DateTimeOffset Now =
        new(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Active_contact_receives_single_use_invitation()
    {
        var admin = Member(TeamRole.Admin);
        var client = Register(admin);
        var contact = client.AddContact(
            admin,
            new ClientContactData(
                "Maria Cliente",
                "maria@example.com",
                null,
                ClientContactRole.Owner),
            Now);
        client.PullDomainEvents();

        var invitation = client.IssuePortalInvitation(
            contact.Id,
            admin,
            new string('a', 64),
            Now.AddHours(24),
            Now);

        Assert.Null(invitation.ConsumedAt);
        var issued = Assert.Single(
            client.PullDomainEvents().OfType<ClientPortalInvitationIssued>());
        Assert.Equal(invitation.Id, issued.InvitationId);
        invitation.Consume(Now.AddMinutes(1));
        Assert.Equal(Now.AddMinutes(1), invitation.ConsumedAt);
        Assert.Throws<DomainConflictException>(
            () => invitation.Consume(Now.AddMinutes(2)));
    }

    [Fact]
    public void Valid_pending_invitation_prevents_duplicate_and_expired_invite_is_rejected()
    {
        var admin = Member(TeamRole.Admin);
        var client = Register(admin);
        var contact = client.AddContact(
            admin,
            new ClientContactData(
                "Maria Cliente",
                "maria@example.com",
                null,
                ClientContactRole.Owner),
            Now);
        client.IssuePortalInvitation(
            contact.Id,
            admin,
            new string('a', 64),
            Now.AddHours(24),
            Now);

        Assert.Throws<DomainConflictException>(
            () => client.IssuePortalInvitation(
                contact.Id,
                admin,
                new string('b', 64),
                Now.AddHours(48),
                Now.AddMinutes(1)));
        Assert.Throws<DomainValidationException>(
            () => client.PortalInvitations.Single().EnsureUsable(Now.AddHours(24)));
    }

    private static TeamMember Member(TeamRole role) =>
        new(
            OfficeId,
            $"{role.ToString().ToLowerInvariant()}@example.com",
            role.ToString(),
            role,
            Now);

    private static Client Register(TeamMember actor) =>
        Client.Register(
            actor,
            actor,
            new ClientRegistrationData(
                EntityType.Company,
                "12345678000195",
                "Cliente Exemplo Ltda",
                null,
                ServiceScope.Services,
                null,
                null,
                new DateOnly(2026, 10, 14)),
            new DateOnly(2026, 10, 14),
            Now);
}

