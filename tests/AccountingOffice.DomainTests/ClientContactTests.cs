using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class ClientContactTests
{
    private static readonly Guid OfficeId =
        Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly DateTimeOffset Now =
        new(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Admin_adds_normalized_contact_and_emits_event()
    {
        var admin = Member(TeamRole.Admin);
        var client = Register(admin);
        client.PullDomainEvents();

        client.AddContact(
            admin,
            new ClientContactData(
                "  Maria Cliente  ",
                "  MARIA@EXAMPLE.COM  ",
                " 31999999999 ",
                ClientContactRole.Finance),
            Now.AddMinutes(1));

        var contact = Assert.Single(client.Contacts);
        Assert.Equal("Maria Cliente", contact.FullName);
        Assert.Equal("maria@example.com", contact.Email);
        Assert.Equal("31999999999", contact.Phone);
        var added = Assert.Single(client.PullDomainEvents().OfType<ClientContactAdded>());
        Assert.Equal(contact.Id, added.ContactId);
        Assert.Equal(ClientContactRole.Finance, added.Role);
    }

    [Fact]
    public void Duplicate_active_email_is_rejected_case_insensitively()
    {
        var admin = Member(TeamRole.Admin);
        var client = Register(admin);
        client.AddContact(admin, Contact("contact@example.com"), Now.AddMinutes(1));

        Assert.Throws<DomainConflictException>(
            () => client.AddContact(
                admin,
                Contact("CONTACT@example.com"),
                Now.AddMinutes(2)));
    }

    [Theory]
    [InlineData(TeamRole.Viewer, false)]
    [InlineData(TeamRole.Accountant, true)]
    public void Unauthorized_member_cannot_add_contact(TeamRole role, bool anotherOffice)
    {
        var admin = Member(TeamRole.Admin);
        var actor = anotherOffice
            ? new TeamMember(
                Guid.NewGuid(),
                "outside@example.com",
                "Externo",
                role,
                Now)
            : Member(role);
        var client = anotherOffice ? Register(admin) : Register(admin, actor);

        Assert.Throws<DomainAuthorizationException>(
            () => client.AddContact(actor, Contact("contact@example.com"), Now.AddMinutes(1)));
    }

    [Fact]
    public void Invalid_contact_email_is_rejected()
    {
        var admin = Member(TeamRole.Admin);
        var client = Register(admin);

        Assert.Throws<DomainValidationException>(
            () => client.AddContact(admin, Contact("invalid"), Now.AddMinutes(1)));
    }

    private static ClientContactData Contact(string email) =>
        new("Contato", email, null, ClientContactRole.Operational);

    private static TeamMember Member(TeamRole role) =>
        new(
            OfficeId,
            $"{role.ToString().ToLowerInvariant()}@example.com",
            role.ToString(),
            role,
            Now);

    private static Client Register(TeamMember actor, TeamMember? responsible = null) =>
        Client.Register(
            actor,
            responsible ?? actor,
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

