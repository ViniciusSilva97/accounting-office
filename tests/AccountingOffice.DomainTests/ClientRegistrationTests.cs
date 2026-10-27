using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class ClientRegistrationTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 10, 15, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 10, 14);

    [Fact]
    public void Admin_registers_client_with_assignment_tasks_and_event()
    {
        var admin = Member(TeamRole.Admin);

        var client = Client.Register(admin, admin, Data(), Today, Now);

        Assert.Equal(admin.OfficeId, client.OfficeId);
        Assert.Equal("12345678000195", client.TaxId);
        Assert.Equal(ClientStatus.Onboarding, client.Status);
        Assert.Equal(6, client.OnboardingTasks.Count);
        Assert.Contains(
            client.Assignments,
            assignment => assignment.UserId == admin.Id
                && assignment.AccessLevel == AccessLevel.Responsible);
        var registered = Assert.Single(client.PullDomainEvents());
        var registration = Assert.IsType<ClientRegistered>(registered);
        Assert.Equal(6, registration.OnboardingTasksCreated);
    }

    [Fact]
    public void Analyst_cannot_register_client()
    {
        var analyst = Member(TeamRole.Analyst);

        Assert.Throws<DomainAuthorizationException>(
            () => Client.Register(analyst, analyst, Data(), Today, Now));
    }

    [Fact]
    public void Responsible_must_belong_to_same_office()
    {
        var admin = Member(TeamRole.Admin);
        var outsider = Member(TeamRole.Accountant, Guid.NewGuid());

        Assert.Throws<DomainValidationException>(
            () => Client.Register(admin, outsider, Data(), Today, Now));
    }

    [Fact]
    public void Document_must_match_entity_type()
    {
        var admin = Member(TeamRole.Admin);
        var invalid = Data() with { EntityType = EntityType.Individual };

        Assert.Throws<DomainValidationException>(
            () => Client.Register(admin, admin, invalid, Today, Now));
    }

    private static TeamMember Member(TeamRole role, Guid? officeId = null) =>
        new(
            officeId ?? Guid.Parse("11111111-1111-1111-1111-111111111111"),
            $"{role.ToString().ToLowerInvariant()}@example.com",
            role.ToString(),
            role,
            Now);

    private static ClientRegistrationData Data() => new(
        EntityType.Company,
        "12.345.678/0001-95",
        "Cliente Exemplo Ltda",
        "Cliente Exemplo",
        ServiceScope.Mixed,
        "cliente@example.com",
        "31999999999",
        Today);
}

