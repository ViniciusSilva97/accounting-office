using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Identity;
using Xunit;

namespace AccountingOffice.DomainTests;

public sealed class ClientDocumentTests
{
    private static readonly Guid OfficeId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ClientId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ContactId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly DateTimeOffset Now = new(2026, 10, 18, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Client_upload_creates_first_immutable_version_and_history()
    {
        var document = Create();

        Assert.Equal(ClientDocumentStatus.Received, document.Status);
        Assert.Equal(new DateOnly(2026, 10, 1), document.Competence);
        var version = Assert.Single(document.Versions);
        Assert.Equal(1, version.Number);
        Assert.Equal(ClientDocumentActorKind.ClientContact, version.UploadedByKind);
        Assert.Equal(ClientDocumentActivityType.Uploaded, Assert.Single(document.Activities).Type);
        Assert.True(document.CanClientDownload(version));
    }

    [Fact]
    public void Office_classifies_versions_and_delivers_latest_version()
    {
        var document = Create();
        var accountant = Member(TeamRole.Accountant);

        Assert.True(
            document.Classify(
                accountant,
                " Guia de outubro ",
                ClientDocumentCategory.Fiscal,
                new DateOnly(2026, 10, 20),
                Now.AddMinutes(1)));
        document.AddOfficeVersion(accountant, File("office/result.pdf"), Now.AddMinutes(2));
        var latest = document.Versions.Single(version => version.Number == 2);
        Assert.False(document.CanClientDownload(latest));
        Assert.Throws<DomainConflictException>(
            () => document.DeliverLatest(accountant, Now.AddMinutes(3)));

        document.CompleteReview(accountant, Now.AddMinutes(3));
        Assert.Equal(ClientDocumentStatus.ReadyForDelivery, document.Status);
        Assert.False(
            document.Classify(
                accountant,
                "Guia de outubro",
                ClientDocumentCategory.Fiscal,
                new DateOnly(2026, 10, 1),
                Now.AddMinutes(4)));
        document.DeliverLatest(accountant, Now.AddMinutes(4));

        Assert.Equal(ClientDocumentStatus.Delivered, document.Status);
        Assert.Equal(latest.Id, document.DeliveredVersionId);
        Assert.True(document.CanClientDownload(latest));
        Assert.Equal(5, document.Activities.Count);
        Assert.Throws<DomainConflictException>(
            () => document.DeliverLatest(accountant, Now.AddMinutes(5)));
    }

    [Fact]
    public void Review_requires_classification_and_is_completed_only_once()
    {
        var document = Create();
        var accountant = Member(TeamRole.Accountant);

        Assert.Throws<DomainConflictException>(
            () => document.CompleteReview(accountant, Now.AddMinutes(1)));
        document.Classify(
            accountant,
            document.Title,
            ClientDocumentCategory.Accounting,
            document.Competence,
            Now.AddMinutes(2));
        document.CompleteReview(accountant, Now.AddMinutes(3));

        Assert.Equal(ClientDocumentStatus.ReadyForDelivery, document.Status);
        Assert.Equal(
            ClientDocumentActivityType.ReviewCompleted,
            document.Activities.Last().Type);
        Assert.Throws<DomainConflictException>(
            () => document.CompleteReview(accountant, Now.AddMinutes(4)));
        Assert.True(
            document.Classify(
                accountant,
                "Documento retificado",
                ClientDocumentCategory.Accounting,
                document.Competence,
                Now.AddMinutes(5)));
        Assert.Equal(ClientDocumentStatus.UnderReview, document.Status);
    }

    [Fact]
    public void Viewer_and_member_from_another_office_cannot_change_document()
    {
        var document = Create();

        Assert.Throws<DomainAuthorizationException>(
            () => document.Classify(
                Member(TeamRole.Viewer),
                document.Title,
                document.Category,
                document.Competence,
                Now));
        var otherOfficeMember = new TeamMember(
            Guid.NewGuid(),
            "other@example.com",
            "Outro",
            TeamRole.Accountant,
            Now);
        Assert.Throws<DomainAuthorizationException>(
            () => document.AddOfficeVersion(
                otherOfficeMember,
                File("other/file.pdf"),
                Now));
    }

    [Fact]
    public void Empty_or_invalid_file_is_rejected()
    {
        Assert.Throws<DomainValidationException>(
            () => ClientDocument.Create(
                OfficeId,
                ClientId,
                ClientDocumentActorKind.ClientContact,
                ContactId,
                "Documento",
                ClientDocumentCategory.Other,
                null,
                new StoredClientDocumentData("", "file.pdf", "application/pdf", 1, "hash"),
                Now));
    }

    private static ClientDocument Create() => ClientDocument.Create(
        OfficeId,
        ClientId,
        ClientDocumentActorKind.ClientContact,
        ContactId,
        " Documento mensal ",
        ClientDocumentCategory.Other,
        new DateOnly(2026, 10, 18),
        File("client/original.pdf"),
        Now);

    private static StoredClientDocumentData File(string key) =>
        new(key, Path.GetFileName(key), "application/pdf", 128, new string('a', 64));

    private static TeamMember Member(TeamRole role) => new(
        OfficeId,
        $"{role.ToString().ToLowerInvariant()}@example.com",
        role.ToString(),
        role,
        Now);
}

