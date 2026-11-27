using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Domain.BusinessFiles;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class BusinessFileRelationTests
{
    private static readonly Guid OfficeId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ClientId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid OtherClientId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid ActorId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 9, 0, 0, TimeSpan.Zero);
    private static readonly string ReferenceHash = new('b', 64);

    [Fact]
    public void Event_and_document_are_related_bidirectionally_regardless_of_order()
    {
        var fiscalDocument = File(
            ClientId,
            "nota.xml",
            "NF-e",
            BusinessFileReferenceRole.PrimaryDocument);
        var fiscalEvent = File(
            ClientId,
            "cancelamento.xml",
            "Evento de cancelamento NF-e",
            BusinessFileReferenceRole.RelatedDocument);

        var snapshots = BusinessFileSnapshotFactory.CreateForClient(
            [fiscalEvent, fiscalDocument]);
        var eventSnapshot = Assert.Single(snapshots, item => item.Id == fiscalEvent.Id);
        var documentSnapshot = Assert.Single(snapshots, item => item.Id == fiscalDocument.Id);

        var source = Assert.Single(eventSnapshot.Relations);
        Assert.Equal(fiscalDocument.Id, source.FileId);
        Assert.Equal(BusinessFileRelationKind.SourceDocument, source.Kind);
        var relatedEvent = Assert.Single(documentSnapshot.Relations);
        Assert.Equal(fiscalEvent.Id, relatedEvent.FileId);
        Assert.Equal(BusinessFileRelationKind.RelatedEvent, relatedEvent.Kind);
    }

    [Fact]
    public void Matching_hashes_from_different_clients_are_never_related()
    {
        var fiscalDocument = File(
            ClientId,
            "nota.xml",
            "NF-e",
            BusinessFileReferenceRole.PrimaryDocument);
        var foreignEvent = File(
            OtherClientId,
            "evento-outro-cliente.xml",
            "Evento de cancelamento NF-e",
            BusinessFileReferenceRole.RelatedDocument);

        var snapshots = BusinessFileSnapshotFactory.CreateForClient(
            [fiscalDocument, foreignEvent]);

        Assert.All(snapshots, snapshot => Assert.Empty(snapshot.Relations));
    }

    [Fact]
    public void Matching_references_remain_separate_across_offices_even_with_the_same_client_key()
    {
        var document = File(ClientId, "nota.xml", "NF-e", BusinessFileReferenceRole.PrimaryDocument);
        var otherOfficeEvent = File(ClientId, "evento.xml", "Evento NF-e",
            BusinessFileReferenceRole.RelatedDocument, Guid.NewGuid());

        var snapshots = BusinessFileSnapshotFactory.CreateForClient([document, otherOfficeEvent]);

        Assert.Equal(2, snapshots.Count);
        Assert.All(snapshots, snapshot => Assert.Empty(snapshot.Relations));
    }

    private static BusinessFile File(
        Guid clientId,
        string fileName,
        string format,
        BusinessFileReferenceRole role,
        Guid? officeId = null)
    {
        var file = BusinessFile.Create(
            officeId ?? OfficeId,
            clientId,
            BusinessFileActorKind.OfficeMember,
            ActorId,
            new StoredBusinessFileData(
                $"test/{Guid.NewGuid():N}.xml",
                fileName,
                "application/xml",
                100,
                Convert.ToHexString(Guid.NewGuid().ToByteArray())
                    .PadRight(64, '0')
                    .ToLowerInvariant()),
            Now);
        file.Queue(Now.AddMinutes(1));
        var analysis = file.BeginAnalysis("TestHandler", "1.0.0", Now.AddMinutes(2));
        file.CompleteAnalysis(analysis.Id, format, "1.00", [], Now.AddMinutes(3));
        file.RegisterReferences(
            [
                new BusinessFileReferenceData(
                    BusinessFileReferenceHasher.NFeAccessKeyScheme,
                    ReferenceHash,
                    role),
            ],
            Now.AddMinutes(4));
        return file;
    }
}
