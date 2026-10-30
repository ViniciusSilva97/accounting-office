using System.Security.Cryptography;
using System.Text;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.UnifiedFiles;
using AccountingOffice.Domain.BusinessFiles;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Infrastructure.BusinessFiles;
using AccountingOffice.Infrastructure.Persistence;
using AccountingOffice.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class BusinessFileFlowTests
{
    private const string DefaultConnection =
        "Host=localhost;Port=5432;Database=accounting_test;Username=accounting;Password=accounting";

    [Fact]
    public async Task PostgreSql_processing_lease_is_exclusive_and_reusable()
    {
        var connection = Environment.GetEnvironmentVariable("TEST_DATABASE_CONNECTION")
            ?? DefaultConnection;
        var provider = new PostgreSqlBusinessFileProcessingLeaseProvider(
            connection,
            NullLogger<PostgreSqlBusinessFileProcessingLeaseProvider>.Instance);
        var fileId = Guid.NewGuid();

        {
            await using var first = Assert.IsAssignableFrom<IBusinessFileProcessingLease>(
                await provider.TryAcquireAsync(fileId, CancellationToken.None));
            Assert.Null(await provider.TryAcquireAsync(fileId, CancellationToken.None));

            await using var independent = Assert.IsAssignableFrom<IBusinessFileProcessingLease>(
                await provider.TryAcquireAsync(Guid.NewGuid(), CancellationToken.None));
        }

        await using var reacquired = Assert.IsAssignableFrom<IBusinessFileProcessingLease>(
            await provider.TryAcquireAsync(fileId, CancellationToken.None));
    }

    [Fact]
    public async Task Upload_analysis_idempotency_isolation_and_immutability_are_enforced()
    {
        await using var dbContext = CreateDbContext();
        await dbContext.Database.EnsureDeletedAsync();
        await dbContext.Database.MigrateAsync();

        var offices = new OfficeRepository(dbContext);
        var members = new TeamMemberRepository(dbContext);
        var clients = new ClientRepository(dbContext);
        var audit = new AuditRepository(dbContext);
        var clock = new FixedClock();
        var setup = await new BootstrapOfficeHandler(
            offices,
            members,
            audit,
            new FakeIdentityProvisioner(),
            dbContext,
            clock).HandleAsync(
                new BootstrapOfficeCommand(
                    "Escritório Exemplo Ltda",
                    "Escritório Exemplo",
                    "00.000.000/0001-00",
                    "contato@example.com",
                    "admin@example.com",
                    "Administrador",
                    "Admin#2026"),
                CancellationToken.None);

        var register = new RegisterClientHandler(clients, members, audit, dbContext, clock);
        var first = await RegisterAsync(
            register,
            setup.AdminId,
            "12.345.678/0001-95",
            "Cliente Permitido Ltda");
        var second = await RegisterAsync(
            register,
            setup.AdminId,
            "98.765.432/0001-99",
            "Cliente Isolado Ltda");
        var addContact = new AddClientContactHandler(
            clients,
            members,
            audit,
            dbContext,
            clock);
        first = await AddContactAsync(
            addContact,
            setup.AdminId,
            first.Id,
            "primeiro@example.com");
        second = await AddContactAsync(
            addContact,
            setup.AdminId,
            second.Id,
            "segundo@example.com");
        var firstContact = first.Contacts.Single();
        var secondContact = second.Contacts.Single();

        var repository = new BusinessFileRepository(dbContext);
        var storage = new FakeBusinessFileStorage();
        var processingCoordinator = new BusinessFileProcessingCoordinator();
        var leaseProvider = new FakeBusinessFileProcessingLeaseProvider();
        var processor = new ProcessBusinessFileHandler(
            repository,
            storage,
            new BusinessFileHandlerCatalog(
                [new ReferenceXmlBusinessFileHandler(), new GenericXmlBusinessFileHandler()]),
            dbContext,
            clock,
            leaseProvider,
            processingCoordinator);
        var upload = new UploadBusinessFileHandler(
            clients,
            members,
            repository,
            storage,
            processor,
            dbContext,
            clock,
            processingCoordinator);

        const string xml = "<?xml version=\"1.0\"?><root versao=\"1.2\"><item /></root>";
        var analyzed = await upload.HandleAsync(
            Command(setup.AdminId, first.Id, "sample.xml", xml),
            CancellationToken.None);

        Assert.Equal(BusinessFileStatus.Completed, analyzed.Status);
        Assert.Equal("XML:root", analyzed.DetectedFormat);
        Assert.Equal("1.2", analyzed.DetectedLayoutVersion);
        Assert.Equal(
            "XML_STRUCTURE_VALID",
            Assert.Single(Assert.Single(analyzed.Analyses).Findings).Code);
        Assert.Equal(1, storage.Count);

        var duplicate = await upload.HandleWithResultAsync(
            Command(setup.AdminId, first.Id, "copy.xml", xml),
            CancellationToken.None);
        Assert.True(duplicate.WasDuplicate);
        Assert.Equal(analyzed.Id, duplicate.File.Id);
        Assert.Equal(1, storage.Count);

        var reanalyze = new ReanalyzeBusinessFileHandler(
            clients,
            members,
            repository,
            processor,
            dbContext,
            clock,
            processingCoordinator);
        var reanalyzed = await reanalyze.HandleAsync(
            new ReanalyzeBusinessFileCommand(setup.AdminId, first.Id, analyzed.Id),
            CancellationToken.None);
        Assert.Equal(BusinessFileStatus.Completed, reanalyzed.Status);
        Assert.Equal(2, reanalyzed.Analyses.Count);
        Assert.All(
            reanalyzed.Analyses,
            analysis => Assert.Equal("GenericXmlBusinessFileHandler", analysis.HandlerName));
        Assert.Equal(analyzed.Sha256, reanalyzed.Sha256);
        Assert.Equal(1, storage.Count);
        await Assert.ThrowsAsync<DomainAuthorizationException>(
            () => reanalyze.HandleAsync(
                new ReanalyzeBusinessFileCommand(setup.AdminId, second.Id, analyzed.Id),
                CancellationToken.None));

        const string portalXml =
            "<?xml version=\"1.0\"?><portal versao=\"2.0\"><item /></portal>";
        var portalUploaded = await upload.HandlePortalAsync(
            new UploadPortalBusinessFileCommand(
                first.Id,
                firstContact.Id,
                Upload("portal.xml", portalXml)),
            CancellationToken.None);
        Assert.Equal(BusinessFileStatus.Completed, portalUploaded.Status);
        Assert.Equal("XML:portal", portalUploaded.DetectedFormat);
        Assert.Equal(2, storage.Count);

        await Assert.ThrowsAsync<DomainAuthorizationException>(
            () => upload.HandlePortalAsync(
                new UploadPortalBusinessFileCommand(
                    first.Id,
                    secondContact.Id,
                    Upload("forbidden.xml", portalXml)),
                CancellationToken.None));

        var batch = new QueueBusinessFileBatchHandler(upload);
        const string batchXml =
            "<?xml version=\"1.0\"?><batch versao=\"3.0\"><item /></batch>";
        var batchResult = await batch.HandleOfficeAsync(
            new QueueOfficeBusinessFileBatchCommand(
                setup.AdminId,
                first.Id,
                [
                    BatchUpload("batch.xml", batchXml),
                    BatchUpload("duplicate.xml", xml),
                    BatchUpload("not-supported-in-batch.pdf", "PDF"),
                ]),
            CancellationToken.None);
        Assert.Equal(3, batchResult.Total);
        Assert.Equal(1, batchResult.Queued);
        Assert.Equal(1, batchResult.Duplicates);
        Assert.Equal(1, batchResult.Rejected);
        var queuedOfficeFile = batchResult.Items.Single(
            item => item.File?.Status == BusinessFileStatus.Queued).File!;
        Assert.Contains(
            queuedOfficeFile.Id,
            await repository.ListQueuedIdsAsync(10, CancellationToken.None));
        leaseProvider.Available = false;
        var deferred = await processor.HandleAsync(
            queuedOfficeFile.Id,
            CancellationToken.None);
        Assert.Equal(BusinessFileStatus.Queued, deferred.Status);
        Assert.Empty(deferred.Analyses);
        leaseProvider.Available = true;
        Assert.Equal(
            BusinessFileStatus.Completed,
            (await processor.HandleAsync(
                queuedOfficeFile.Id,
                CancellationToken.None)).Status);

        const string portalBatchXml =
            "<?xml version=\"1.0\"?><portalBatch versao=\"3.1\"><item /></portalBatch>";
        var portalBatchResult = await batch.HandlePortalAsync(
            new QueuePortalBusinessFileBatchCommand(
                first.Id,
                firstContact.Id,
                [BatchUpload("portal-batch.xml", portalBatchXml)]),
            CancellationToken.None);
        var queuedPortalFile = Assert.Single(portalBatchResult.Items).File!;
        Assert.Equal(BusinessFileStatus.Queued, queuedPortalFile.Status);
        Assert.Equal(
            BusinessFileStatus.Completed,
            (await processor.HandleAsync(
                queuedPortalFile.Id,
                CancellationToken.None)).Status);
        await Assert.ThrowsAsync<DomainAuthorizationException>(
            () => batch.HandlePortalAsync(
                new QueuePortalBusinessFileBatchCommand(
                    first.Id,
                    secondContact.Id,
                    [BatchUpload("forbidden-batch.xml", "<forbidden />")]),
                CancellationToken.None));

        await Assert.ThrowsAsync<DomainValidationException>(
            () => batch.HandleOfficeAsync(
                new QueueOfficeBusinessFileBatchCommand(
                    setup.AdminId,
                    first.Id,
                    Enumerable.Range(1, 21)
                        .Select(index => BatchUpload($"item-{index}.xml", $"<item>{index}</item>"))
                        .ToArray()),
                CancellationToken.None));
        await Assert.ThrowsAsync<DomainValidationException>(
            () => batch.HandleOfficeAsync(
                new QueueOfficeBusinessFileBatchCommand(
                    setup.AdminId,
                    first.Id,
                    Enumerable.Range(1, 6)
                        .Select(index => BatchUpload(
                            $"large-{index}.xml",
                            $"<large>{index}</large>",
                            9 * 1024 * 1024))
                        .ToArray()),
                CancellationToken.None));
        await Assert.ThrowsAsync<DomainValidationException>(
            () => batch.HandleOfficeAsync(
                new QueueOfficeBusinessFileBatchCommand(
                    setup.AdminId,
                    first.Id,
                    []),
                CancellationToken.None));
        await Assert.ThrowsAsync<DomainValidationException>(
            () => batch.HandleOfficeAsync(
                new QueueOfficeBusinessFileBatchCommand(
                    setup.AdminId,
                    first.Id,
                    [BatchUpload("empty.xml", "<empty />", 0)]),
                CancellationToken.None));
        await Assert.ThrowsAsync<DomainValidationException>(
            () => batch.HandleOfficeAsync(
                new QueueOfficeBusinessFileBatchCommand(
                    setup.AdminId,
                    first.Id,
                    [BatchUpload("too-large.xml", "<large />", 10 * 1024 * 1024 + 1)]),
                CancellationToken.None));

        storage.FailOpenRead = true;
        var inaccessible = await upload.HandleAsync(
            Command(
                setup.AdminId,
                first.Id,
                "temporarily-inaccessible.xml",
                "<temporarilyInaccessible />"),
            CancellationToken.None);
        Assert.Equal(BusinessFileStatus.Failed, inaccessible.Status);
        var safeReadFailure = Assert.Single(inaccessible.Analyses);
        Assert.Equal("BusinessFileSafeReadHandler", safeReadFailure.HandlerName);
        Assert.Equal(
            "O arquivo não pôde ser aberto para análise com segurança.",
            safeReadFailure.FailureSummary);
        Assert.DoesNotContain(
            "storage-path-secret",
            safeReadFailure.FailureSummary,
            StringComparison.OrdinalIgnoreCase);

        storage.FailOpenRead = false;
        var recovered = await reanalyze.HandleAsync(
            new ReanalyzeBusinessFileCommand(
                setup.AdminId,
                first.Id,
                inaccessible.Id),
            CancellationToken.None);
        Assert.Equal(BusinessFileStatus.Completed, recovered.Status);
        Assert.Equal(2, recovered.Analyses.Count);
        Assert.Contains(
            recovered.Analyses,
            analysis => analysis.HandlerName == "BusinessFileSafeReadHandler"
                && analysis.Status == BusinessFileAnalysisStatus.Failed);

        var unsupported = await upload.HandleAsync(
            Command(setup.AdminId, first.Id, "clock.afd", "AFD TEST CONTENT"),
            CancellationToken.None);
        Assert.Equal(BusinessFileStatus.Unsupported, unsupported.Status);

        var malicious = await upload.HandleAsync(
            Command(
                setup.AdminId,
                first.Id,
                "malicious.xml",
                "<!DOCTYPE root [<!ENTITY x SYSTEM \"file:///etc/passwd\">]><root>&x;</root>"),
            CancellationToken.None);
        Assert.Equal(BusinessFileStatus.Failed, malicious.Status);
        Assert.Equal(
            "O arquivo não pôde ser analisado com segurança.",
            Assert.Single(malicious.Analyses).FailureSummary);

        var listed = await new ListBusinessFilesHandler(clients, members, repository)
            .HandleAsync(setup.AdminId, first.Id, CancellationToken.None);
        Assert.Equal(7, listed.Count);
        var listHandler = new ListBusinessFilesHandler(clients, members, repository);
        Assert.Empty(
            await listHandler.HandleAsync(
                setup.AdminId,
                second.Id,
                CancellationToken.None));
        Assert.Equal(
            7,
            (await listHandler.HandlePortalAsync(
                first.Id,
                firstContact.Id,
                CancellationToken.None)).Count);
        Assert.Empty(
            await listHandler.HandlePortalAsync(
                second.Id,
                secondContact.Id,
                CancellationToken.None));
        await Assert.ThrowsAsync<DomainAuthorizationException>(
            () => listHandler.HandlePortalAsync(
                first.Id,
                secondContact.Id,
                CancellationToken.None));

        var downloadHandler = new DownloadBusinessFileHandler(
            clients,
            members,
            repository,
            storage);
        var download = await downloadHandler.HandleAsync(
                setup.AdminId,
                first.Id,
                analyzed.Id,
                CancellationToken.None);
        using var reader = new StreamReader(download.Content, Encoding.UTF8);
        Assert.Equal(xml, await reader.ReadToEndAsync());
        await download.Content.DisposeAsync();

        var portalDownload = await downloadHandler.HandlePortalAsync(
            first.Id,
            firstContact.Id,
            analyzed.Id,
            CancellationToken.None);
        using var portalReader = new StreamReader(portalDownload.Content, Encoding.UTF8);
        Assert.Equal(xml, await portalReader.ReadToEndAsync());
        await portalDownload.Content.DisposeAsync();

        await Assert.ThrowsAsync<DomainAuthorizationException>(
            () => downloadHandler.HandleAsync(
                setup.AdminId,
                second.Id,
                analyzed.Id,
                CancellationToken.None));
        await Assert.ThrowsAsync<DomainAuthorizationException>(
            () => downloadHandler.HandlePortalAsync(
                second.Id,
                secondContact.Id,
                analyzed.Id,
                CancellationToken.None));

        var fiscalDocument = await upload.HandleAsync(
            Command(
                setup.AdminId,
                first.Id,
                "nota-relacionada.xml",
                "<reference role=\"primary\" />"),
            CancellationToken.None);
        var fiscalEvent = await upload.HandleAsync(
            Command(
                setup.AdminId,
                first.Id,
                "evento-relacionado.xml",
                "<reference role=\"related\" />"),
            CancellationToken.None);
        var foreignEvent = await upload.HandleAsync(
            Command(
                setup.AdminId,
                second.Id,
                "evento-outro-cliente.xml",
                "<reference role=\"related\" client=\"other\" />"),
            CancellationToken.None);
        var relatedFiles = await listHandler.HandleAsync(
            setup.AdminId,
            first.Id,
            CancellationToken.None);
        Assert.Contains(
            relatedFiles.Single(item => item.Id == fiscalDocument.Id).Relations,
            relation => relation.FileId == fiscalEvent.Id
                && relation.Kind == BusinessFileRelationKind.RelatedEvent);
        Assert.Contains(
            relatedFiles.Single(item => item.Id == fiscalEvent.Id).Relations,
            relation => relation.FileId == fiscalDocument.Id
                && relation.Kind == BusinessFileRelationKind.SourceDocument);
        var foreignFiles = await listHandler.HandleAsync(
            setup.AdminId,
            second.Id,
            CancellationToken.None);
        Assert.Empty(foreignFiles.Single(item => item.Id == foreignEvent.Id).Relations);
        Assert.Equal(3, await dbContext.BusinessFileReferences.CountAsync());

        var portalPersisted = await dbContext.BusinessFiles.FirstAsync(
            item => item.Id == portalUploaded.Id);
        Assert.Equal(BusinessFileActorKind.ClientContact, portalPersisted.UploadedByKind);
        Assert.Equal(firstContact.Id, portalPersisted.UploadedById);

        var persisted = await dbContext.BusinessFiles.FirstAsync(
            item => item.Id == analyzed.Id);
        Assert.Equal(2, persisted.Analyses.Count);
        Assert.Equal(analyzed.Sha256, persisted.Sha256);
        dbContext.Entry(persisted)
            .Property(item => item.OriginalFileName)
            .CurrentValue = "changed.xml";
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => dbContext.SaveChangesAsync());
    }

    private static UploadBusinessFileCommand Command(
        Guid actorId,
        Guid clientId,
        string name,
        string content) =>
        new(actorId, clientId, Upload(name, content));

    private static BusinessFileUpload Upload(string name, string content) =>
        new(
            new MemoryStream(Encoding.UTF8.GetBytes(content)),
            name,
            name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
                ? "application/xml"
                : "text/plain");

    private static BusinessFileBatchUpload BatchUpload(
        string name,
        string content,
        long? declaredSize = null) =>
        new(Upload(name, content), declaredSize ?? Encoding.UTF8.GetByteCount(content));

    private static async Task<ClientSnapshot> RegisterAsync(
        RegisterClientHandler handler,
        Guid actorId,
        string taxId,
        string legalName) =>
        await handler.HandleAsync(
            new RegisterClientCommand(
                actorId,
                null,
                EntityType.Company,
                taxId,
                legalName,
                legalName,
                ServiceScope.Services,
                "cliente@example.com",
                "31999999999",
                new DateOnly(2026, 10, 20)),
            CancellationToken.None);

    private static async Task<ClientSnapshot> AddContactAsync(
        AddClientContactHandler handler,
        Guid actorId,
        Guid clientId,
        string email) =>
        await handler.HandleAsync(
            new AddClientContactCommand(
                actorId,
                clientId,
                "Contato Cliente",
                email,
                "31999999999",
                ClientContactRole.Owner),
            CancellationToken.None);

    private static AccountingOfficeDbContext CreateDbContext()
    {
        var connection = Environment.GetEnvironmentVariable("TEST_DATABASE_CONNECTION")
            ?? DefaultConnection;
        var options = new DbContextOptionsBuilder<AccountingOfficeDbContext>()
            .UseNpgsql(connection)
            .Options;
        return new AccountingOfficeDbContext(options);
    }

    private sealed class FixedClock : IApplicationClock
    {
        private DateTimeOffset _now = new(2026, 10, 20, 18, 0, 0, TimeSpan.Zero);
        public DateTimeOffset UtcNow => _now = _now.AddSeconds(1);
        public DateOnly Today(string timezone) => new(2026, 10, 20);
    }

    private sealed class FakeIdentityProvisioner : IIdentityProvisioner
    {
        public Task CreateAsync(
            Guid teamMemberId,
            Guid officeId,
            string email,
            string fullName,
            TeamRole role,
            string password,
            CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeBusinessFileStorage : IBusinessFileStorage
    {
        private readonly Dictionary<string, byte[]> _files = [];
        public int Count => _files.Count;
        public bool FailOpenRead { get; set; }

        public async Task<StoredBusinessFileData> SaveAsync(
            Stream content,
            string originalFileName,
            string declaredContentType,
            CancellationToken cancellationToken)
        {
            await using var target = new MemoryStream();
            await content.CopyToAsync(target, cancellationToken);
            var bytes = target.ToArray();
            var extension = Path.GetExtension(originalFileName);
            var key = $"test/{Guid.NewGuid():N}{extension}";
            _files[key] = bytes;
            return new StoredBusinessFileData(
                key,
                originalFileName,
                declaredContentType,
                bytes.Length,
                Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
        }

        public Task<Stream> OpenReadAsync(
            string storageKey,
            CancellationToken cancellationToken)
        {
            if (FailOpenRead)
            {
                throw new InvalidOperationException(
                    "storage-path-secret: simulated infrastructure failure");
            }

            Stream stream = new MemoryStream(_files[storageKey], writable: false);
            return Task.FromResult(stream);
        }

        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
        {
            _files.Remove(storageKey);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeBusinessFileProcessingLeaseProvider
        : IBusinessFileProcessingLeaseProvider
    {
        public bool Available { get; set; } = true;

        public Task<IBusinessFileProcessingLease?> TryAcquireAsync(
            Guid fileId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IBusinessFileProcessingLease?>(
                Available ? new Lease() : null);

        private sealed class Lease : IBusinessFileProcessingLease
        {
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private sealed class ReferenceXmlBusinessFileHandler : IBusinessFileHandler
    {
        public string Name => nameof(ReferenceXmlBusinessFileHandler);
        public string Version => "1.0.0";
        public int Priority => 100;

        public bool CanHandle(BusinessFileProbe probe) =>
            Encoding.UTF8.GetString(probe.Prefix.Span)
                .Contains("<reference", StringComparison.Ordinal);

        public Task<BusinessFileDetection> DetectAsync(
            BusinessFileProbe probe,
            CancellationToken cancellationToken) =>
            Task.FromResult(new BusinessFileDetection("Referência fiscal", "1.00", 1m, "teste"));

        public async Task<BusinessFileAnalysisResult> AnalyzeAsync(
            BusinessFileAnalysisInput input,
            CancellationToken cancellationToken)
        {
            using var reader = new StreamReader(input.Content, Encoding.UTF8, leaveOpen: true);
            var xml = await reader.ReadToEndAsync(cancellationToken);
            var role = xml.Contains("role=\"primary\"", StringComparison.Ordinal)
                ? BusinessFileReferenceRole.PrimaryDocument
                : BusinessFileReferenceRole.RelatedDocument;
            return new BusinessFileAnalysisResult(
                [],
                [
                    BusinessFileReferenceHasher.Create(
                        BusinessFileReferenceHasher.NFeAccessKeyScheme,
                        "31261012345678000195550010000001231876543210",
                        role),
                ]);
        }

        public Task<BusinessFileGeneratedArtifact?> GenerateAsync(
            BusinessFileGenerationRequest request,
            CancellationToken cancellationToken) =>
            Task.FromResult<BusinessFileGeneratedArtifact?>(null);
    }
}

