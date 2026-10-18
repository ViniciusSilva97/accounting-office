using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.ServiceRequests;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class ServiceRequestTests
{
    private static readonly Guid OfficeId =
        Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ClientId =
        Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ContactId =
        Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly DateTimeOffset Now =
        new(2026, 10, 18, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Client_contact_opens_request_with_initial_history()
    {
        var request = Open();

        Assert.Equal(ServiceRequestStatus.Open, request.Status);
        Assert.Equal("Enviar folha", request.Title);
        Assert.Equal(ContactId, request.CreatedByContactId);
        var activity = Assert.Single(request.Activities);
        Assert.Equal(ServiceRequestActivityType.Opened, activity.Type);
        Assert.Equal(ServiceRequestActorKind.ClientContact, activity.ActorKind);
        Assert.Equal(ContactId, activity.ActorId);
    }

    [Fact]
    public void Request_requires_title_and_description()
    {
        Assert.Throws<DomainValidationException>(
            () => ServiceRequest.Open(
                OfficeId,
                ClientId,
                ContactId,
                new OpenServiceRequestData(
                    ServiceRequestType.Payroll,
                    ServiceRequestPriority.Normal,
                    " ",
                    "Descrição"),
                Now));
        Assert.Throws<DomainValidationException>(
            () => ServiceRequest.Open(
                OfficeId,
                ClientId,
                ContactId,
                new OpenServiceRequestData(
                    ServiceRequestType.Payroll,
                    ServiceRequestPriority.Normal,
                    "Título",
                    " "),
                Now));
    }

    [Fact]
    public void Office_member_triages_and_closes_request_with_history()
    {
        var request = Open();
        var accountant = Member(TeamRole.Accountant);

        Assert.True(
            request.Triage(
                accountant,
                accountant,
                new TriageServiceRequestData(
                    ServiceRequestStatus.Resolved,
                    ServiceRequestPriority.High,
                    new DateOnly(2026, 10, 20)),
                new DateOnly(2026, 10, 18),
                Now.AddHours(1)));

        Assert.Equal(ServiceRequestStatus.Resolved, request.Status);
        Assert.Equal(accountant.Id, request.AssignedTo);
        Assert.Equal(Now.AddHours(1), request.ClosedAt);
        var activity = Assert.Single(
            request.Activities,
            item => item.Type == ServiceRequestActivityType.Triaged);
        Assert.Equal(ServiceRequestStatus.Open, activity.PreviousStatus);
        Assert.Equal(ServiceRequestStatus.Resolved, activity.CurrentStatus);
    }

    [Fact]
    public void Viewer_and_invalid_transition_are_rejected()
    {
        var request = Open();

        Assert.Throws<DomainAuthorizationException>(
            () => request.Triage(
                Member(TeamRole.Viewer),
                null,
                new TriageServiceRequestData(
                    ServiceRequestStatus.InProgress,
                    ServiceRequestPriority.Normal,
                    null),
                new DateOnly(2026, 10, 18),
                Now));

        request.Triage(
            Member(TeamRole.Accountant),
            null,
            new TriageServiceRequestData(
                ServiceRequestStatus.Cancelled,
                ServiceRequestPriority.Normal,
                null),
            new DateOnly(2026, 10, 18),
            Now);
        Assert.Throws<DomainConflictException>(
            () => request.Triage(
                Member(TeamRole.Accountant),
                null,
                new TriageServiceRequestData(
                    ServiceRequestStatus.Resolved,
                    ServiceRequestPriority.Normal,
                    null),
                new DateOnly(2026, 10, 18),
                Now));
    }

    private static ServiceRequest Open() => ServiceRequest.Open(
        OfficeId,
        ClientId,
        ContactId,
        new OpenServiceRequestData(
            ServiceRequestType.Payroll,
            ServiceRequestPriority.Normal,
            " Enviar folha ",
            "Processar a folha mensal."),
        Now);

    private static TeamMember Member(TeamRole role) => new(
        OfficeId,
        $"{role.ToString().ToLowerInvariant()}-{Guid.NewGuid():N}@example.com",
        role.ToString(),
        role,
        Now);
}
