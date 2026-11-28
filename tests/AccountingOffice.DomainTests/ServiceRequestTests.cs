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
        Assert.Null(request.Kind);
        Assert.Equal("Enviar folha", request.Title);
        Assert.Equal(ContactId, request.CreatedByContactId);
        var activity = Assert.Single(request.Activities);
        Assert.Equal(ServiceRequestActivityType.Opened, activity.Type);
        Assert.Equal(ServiceRequestActorKind.ClientContact, activity.ActorKind);
        Assert.Equal(ContactId, activity.ActorId);
    }

    [Theory]
    [InlineData(ServiceRequestType.General, ServiceRequestKind.PayrollAdmission)]
    [InlineData(ServiceRequestType.Payroll, (ServiceRequestKind)999)]
    public void Request_rejects_invalid_kind(ServiceRequestType type, ServiceRequestKind kind)
    {
        var data = new OpenServiceRequestData(type, ServiceRequestPriority.Normal, "Admissão", "Dados iniciais", kind);

        Assert.Throws<DomainValidationException>(() => ServiceRequest.Open(OfficeId, ClientId, ContactId, data, Now));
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

    [Fact]
    public void Comments_are_normalized_and_closed_requests_reject_collaboration()
    {
        var request = Open();

        request.AddComment(
            ServiceRequestActorKind.ClientContact,
            ContactId,
            "  Documento enviado para conferência.  ",
            Now.AddMinutes(10));

        var comment = Assert.Single(
            request.Activities,
            item => item.Type == ServiceRequestActivityType.Commented);
        Assert.Equal("Documento enviado para conferência.", comment.Message);
        Assert.Equal(Now.AddMinutes(10), request.UpdatedAt);

        var accountant = Member(TeamRole.Accountant);
        request.Triage(
            accountant,
            accountant,
            new TriageServiceRequestData(
                ServiceRequestStatus.Resolved,
                ServiceRequestPriority.Normal,
                null),
            new DateOnly(2026, 10, 18),
            Now.AddMinutes(20));
        Assert.Throws<DomainConflictException>(
            () => request.AddComment(
                ServiceRequestActorKind.ClientContact,
                ContactId,
                "Novo comentário",
                Now.AddMinutes(30)));
    }

    [Fact]
    public void Only_office_comments_can_carry_an_internal_mention()
    {
        var request = Open();
        var mentionedMemberId = Guid.NewGuid();

        request.AddComment(
            ServiceRequestActorKind.OfficeMember,
            Guid.NewGuid(),
            "Confira os documentos recebidos.",
            Now.AddMinutes(10),
            mentionedMemberId);

        var comment = request.Activities.Last();
        Assert.Equal(mentionedMemberId, comment.MentionedTeamMemberId);
        Assert.Throws<DomainValidationException>(
            () => request.AddComment(
                ServiceRequestActorKind.ClientContact,
                ContactId,
                "Tentativa de menção interna.",
                Now.AddMinutes(20),
                mentionedMemberId));
    }

    [Fact]
    public void Approval_is_requested_and_decided_with_append_only_history()
    {
        var request = Open();
        var accountant = Member(TeamRole.Accountant);

        request.RequestApproval(
            accountant,
            "Autoriza o fechamento desta solicitação?",
            Now.AddMinutes(10));

        Assert.Equal(ServiceRequestApprovalStatus.Pending, request.ApprovalStatus);
        Assert.Equal(ServiceRequestStatus.WaitingClient, request.Status);
        Assert.Throws<DomainConflictException>(
            () => request.Triage(
                accountant,
                accountant,
                new TriageServiceRequestData(
                    ServiceRequestStatus.Resolved,
                    ServiceRequestPriority.Normal,
                    null),
                new DateOnly(2026, 10, 18),
                Now.AddMinutes(15)));

        request.DecideApproval(
            ContactId,
            true,
            "Aprovado.",
            Now.AddMinutes(20));

        Assert.Equal(ServiceRequestApprovalStatus.Approved, request.ApprovalStatus);
        Assert.Equal(ServiceRequestStatus.InProgress, request.Status);
        Assert.Equal(Now.AddMinutes(20), request.ApprovalDecidedAt);
        Assert.Equal(3, request.Activities.Count);
        Assert.Contains(
            request.Activities,
            item => item.Type == ServiceRequestActivityType.Approved
                && item.Message == "Aprovado.");
        Assert.Throws<DomainConflictException>(
            () => request.DecideApproval(
                ContactId,
                false,
                null,
                Now.AddMinutes(30)));
    }

    [Fact]
    public void Documents_are_linked_and_unlinked_with_append_only_history()
    {
        var request = Open();
        var documentId = Guid.NewGuid();

        var link = request.LinkDocument(
            ServiceRequestActorKind.ClientContact,
            ContactId,
            documentId,
            ServiceRequestDocumentRole.Supporting,
            Now.AddMinutes(5));

        Assert.True(link.IsActive);
        Assert.Equal(documentId, link.DocumentId);
        Assert.Equal(ServiceRequestDocumentRole.Supporting, link.Role);
        var linked = Assert.Single(
            request.Activities,
            activity => activity.Type == ServiceRequestActivityType.DocumentLinked);
        Assert.Equal(documentId, linked.RelatedDocumentId);
        Assert.Throws<DomainConflictException>(
            () => request.LinkDocument(
                ServiceRequestActorKind.ClientContact,
                ContactId,
                documentId,
                ServiceRequestDocumentRole.Supporting,
                Now.AddMinutes(6)));

        request.UnlinkDocument(
            ServiceRequestActorKind.ClientContact,
            ContactId,
            documentId,
            Now.AddMinutes(10));

        Assert.False(link.IsActive);
        Assert.Equal(Now.AddMinutes(10), link.UnlinkedAt);
        var unlinked = Assert.Single(
            request.Activities,
            activity => activity.Type == ServiceRequestActivityType.DocumentUnlinked);
        Assert.Equal(documentId, unlinked.RelatedDocumentId);
    }

    [Fact]
    public void Closed_request_rejects_document_links()
    {
        var request = Open();
        var accountant = Member(TeamRole.Accountant);
        request.Triage(
            accountant,
            accountant,
            new TriageServiceRequestData(
                ServiceRequestStatus.Resolved,
                ServiceRequestPriority.Normal,
                null),
            new DateOnly(2026, 10, 18),
            Now.AddMinutes(5));

        Assert.Throws<DomainConflictException>(
            () => request.LinkDocument(
                ServiceRequestActorKind.OfficeMember,
                accountant.Id,
                Guid.NewGuid(),
                ServiceRequestDocumentRole.Deliverable,
                Now.AddMinutes(10)));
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

