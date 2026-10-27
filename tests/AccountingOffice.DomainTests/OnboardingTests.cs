using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class OnboardingTests
{
    private static readonly Guid OfficeId =
        Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly DateTimeOffset Now =
        new(2026, 10, 15, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Last_required_task_activates_client_once()
    {
        var admin = Member(TeamRole.Admin);
        var client = Register(admin, admin);
        client.PullDomainEvents();

        foreach (var task in client.OnboardingTasks)
        {
            client.CompleteOnboardingTask(task.Id, admin, Now.AddMinutes(1));
        }

        Assert.Equal(ClientStatus.Active, client.Status);
        var events = client.PullDomainEvents();
        Assert.Equal(6, events.OfType<OnboardingTaskCompleted>().Count());
        Assert.Single(events.OfType<ClientActivated>());
    }

    [Fact]
    public void Completing_task_twice_is_idempotent()
    {
        var admin = Member(TeamRole.Admin);
        var client = Register(admin, admin);
        client.PullDomainEvents();
        var task = client.OnboardingTasks.First();

        client.CompleteOnboardingTask(task.Id, admin, Now.AddMinutes(1));
        client.CompleteOnboardingTask(task.Id, admin, Now.AddMinutes(2));

        Assert.Single(client.PullDomainEvents().OfType<OnboardingTaskCompleted>());
    }

    [Fact]
    public void Assigned_viewer_cannot_complete_task()
    {
        var admin = Member(TeamRole.Admin);
        var viewer = Member(TeamRole.Viewer);
        var client = Register(admin, viewer);

        Assert.Throws<DomainAuthorizationException>(
            () => client.CompleteOnboardingTask(
                client.OnboardingTasks.First().Id,
                viewer,
                Now.AddMinutes(1)));
    }

    [Fact]
    public void User_from_another_office_cannot_change_client()
    {
        var admin = Member(TeamRole.Admin);
        var outsider = new TeamMember(
            Guid.NewGuid(),
            "outsider@example.com",
            "Externo",
            TeamRole.Admin,
            Now);
        var client = Register(admin, admin);

        Assert.Throws<DomainAuthorizationException>(
            () => client.CompleteOnboardingTask(
                client.OnboardingTasks.First().Id,
                outsider,
                Now.AddMinutes(1)));
    }

    private static TeamMember Member(TeamRole role) =>
        new(
            OfficeId,
            $"{role.ToString().ToLowerInvariant()}@example.com",
            role.ToString(),
            role,
            Now);

    private static Client Register(TeamMember actor, TeamMember responsible) =>
        Client.Register(
            actor,
            responsible,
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

