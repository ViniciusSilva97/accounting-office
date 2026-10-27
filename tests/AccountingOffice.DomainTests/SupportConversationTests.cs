using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Support;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class SupportConversationTests
{
    private static readonly Guid OfficeId = Guid.NewGuid();
    private static readonly Guid ClientId = Guid.NewGuid();
    private static readonly Guid ContactId = Guid.NewGuid();
    private static readonly DateTimeOffset Now =
        new(2026, 10, 26, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Client_opens_conversation_with_optional_context()
    {
        var requestId = Guid.NewGuid();
        var documentId = Guid.NewGuid();

        var conversation = SupportConversation.Open(
            OfficeId,
            ClientId,
            ContactId,
            " Dúvida sobre fechamento ",
            " Preciso confirmar este documento. ",
            requestId,
            documentId,
            Now);

        Assert.Equal("Dúvida sobre fechamento", conversation.Subject);
        Assert.Equal(SupportConversationStatus.WaitingOffice, conversation.Status);
        Assert.Equal(requestId, conversation.RelatedServiceRequestId);
        Assert.Equal(documentId, conversation.RelatedDocumentId);
        var entry = Assert.Single(conversation.Entries);
        Assert.Equal(SupportConversationEntryType.Opened, entry.Type);
        Assert.Equal("Preciso confirmar este documento.", entry.Message);
    }

    [Fact]
    public void Replies_move_attention_between_office_and_client()
    {
        var conversation = Open();
        var member = Member(TeamRole.Accountant);

        conversation.AddOfficeMessage(member, "Vamos conferir.", Now.AddMinutes(1));
        Assert.Equal(SupportConversationStatus.WaitingClient, conversation.Status);
        Assert.Equal(member.Id, conversation.AssignedToMemberId);

        conversation.AddClientMessage(ContactId, "Obrigado.", Now.AddMinutes(2));
        Assert.Equal(SupportConversationStatus.WaitingOffice, conversation.Status);
        Assert.Equal(3, conversation.Entries.Count);
    }

    [Fact]
    public void Office_closes_and_reopens_with_append_only_history()
    {
        var conversation = Open();
        var member = Member(TeamRole.Analyst);

        conversation.Close(member, Now.AddMinutes(1));
        Assert.Equal(SupportConversationStatus.Closed, conversation.Status);
        Assert.Equal(Now.AddMinutes(1), conversation.ClosedAt);
        Assert.Throws<DomainConflictException>(
            () => conversation.AddClientMessage(ContactId, "Ainda preciso de ajuda.", Now.AddMinutes(2)));

        conversation.Reopen(member, Now.AddMinutes(3));
        Assert.Equal(SupportConversationStatus.WaitingOffice, conversation.Status);
        Assert.Null(conversation.ClosedAt);
        Assert.Contains(
            conversation.Entries,
            entry => entry.Type == SupportConversationEntryType.Closed);
        Assert.Contains(
            conversation.Entries,
            entry => entry.Type == SupportConversationEntryType.Reopened);
    }

    [Fact]
    public void Viewer_and_member_from_another_office_cannot_reply()
    {
        var conversation = Open();

        Assert.Throws<DomainAuthorizationException>(
            () => conversation.AddOfficeMessage(
                Member(TeamRole.Viewer),
                "Resposta",
                Now.AddMinutes(1)));
        Assert.Throws<DomainAuthorizationException>(
            () => conversation.AddOfficeMessage(
                new TeamMember(
                    Guid.NewGuid(),
                    "externo@example.com",
                    "Externo",
                    TeamRole.Admin,
                    Now),
                "Resposta",
                Now.AddMinutes(1)));
    }

    [Fact]
    public void Subject_and_initial_message_are_required()
    {
        Assert.Throws<DomainValidationException>(
            () => SupportConversation.Open(
                OfficeId,
                ClientId,
                ContactId,
                " ",
                "Mensagem",
                null,
                null,
                Now));
        Assert.Throws<DomainValidationException>(
            () => SupportConversation.Open(
                OfficeId,
                ClientId,
                ContactId,
                "Assunto",
                " ",
                null,
                null,
                Now));
    }

    private static SupportConversation Open() => SupportConversation.Open(
        OfficeId,
        ClientId,
        ContactId,
        "Ajuda",
        "Mensagem inicial",
        null,
        null,
        Now);

    private static TeamMember Member(TeamRole role) => new(
        OfficeId,
        $"{role.ToString().ToLowerInvariant()}-{Guid.NewGuid():N}@example.com",
        role.ToString(),
        role,
        Now);
}
