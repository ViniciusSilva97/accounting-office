using System.Security.Cryptography;
using System.Text;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Application.Clients;
using AccountingOffice.Domain.BusinessFiles;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Infrastructure.Persistence;
using AccountingOffice.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class BusinessFileFlowTests
{
    private const string DefaultConnection =
        "Host=localhost;Port=5432;Database=accounting_test;Username=accounting;Password=accounting";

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
        var processor = new ProcessBusinessFileHandler(
            repository,
            storage,
            new BusinessFileHandlerCatalog([new GenericXmlBusinessFileHandler()]),
            dbContext,
            clock);
        var upload = new UploadBusinessFileHandler(
            clients,
            members,
            repository,
            storage,
            processor,
            dbContext,
            clock);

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
            clock);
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
        Assert.Equal(4, listed.Count);
        var listHandler = new ListBusinessFilesHandler(clients, members, repository);
        Assert.Empty(
            await listHandler.HandleAsync(
                setup.AdminId,
                second.Id,
                CancellationToken.None));
        Assert.Equal(
            4,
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

        var searchHandler = new SearchBusinessFilesHandler(
            clients,
            members,
            offices,
            repository);
        var byName = await searchHandler.HandleAsync(
            setup.AdminId,
            first.Id,
            new SearchBusinessFilesQuery(Term: "sample"),
            CancellationToken.None);
        Assert.Equal(1, byName.TotalCount);
        Assert.Equal(analyzed.Id, Assert.Single(byName.Items).Id);

        var byFormatAndStatus = await searchHandler.HandleAsync(
            setup.AdminId,
            first.Id,
            new SearchBusinessFilesQuery(
                Status: BusinessFileStatus.Completed,
                DetectedFormat: "xml:PORTAL"),
            CancellationToken.None);
        Assert.Equal(1, byFormatAndStatus.TotalCount);
        Assert.Equal(portalUploaded.Id, Assert.Single(byFormatAndStatus.Items).Id);

        var byHashPrefix = await searchHandler.HandleAsync(
            setup.AdminId,
            first.Id,
            new SearchBusinessFilesQuery(Term: analyzed.Sha256[..10].ToUpperInvariant()),
            CancellationToken.None);
        Assert.Equal(analyzed.Id, Assert.Single(byHashPrefix.Items).Id);

        var unsupportedSearch = await searchHandler.HandleAsync(
            setup.AdminId,
            first.Id,
            new SearchBusinessFilesQuery(Status: BusinessFileStatus.Unsupported),
            CancellationToken.None);
        Assert.Equal(1, unsupportedSearch.TotalCount);
        Assert.Equal(BusinessFileStatus.Unsupported, Assert.Single(unsupportedSearch.Items).Status);

        var byLocalDate = await searchHandler.HandleAsync(
            setup.AdminId,
            first.Id,
            new SearchBusinessFilesQuery(
                SentFrom: new DateOnly(2026, 10, 20),
                SentTo: new DateOnly(2026, 10, 20)),
            CancellationToken.None);
        Assert.Equal(4, byLocalDate.TotalCount);

        var outsideLocalDate = await searchHandler.HandleAsync(
            setup.AdminId,
            first.Id,
            new SearchBusinessFilesQuery(
                SentFrom: new DateOnly(2026, 10, 21),
                SentTo: new DateOnly(2026, 10, 21)),
            CancellationToken.None);
        Assert.Empty(outsideLocalDate.Items);

        var firstPage = await searchHandler.HandleAsync(
            setup.AdminId,
            first.Id,
            new SearchBusinessFilesQuery(Page: 1, PageSize: 2),
            CancellationToken.None);
        var secondPage = await searchHandler.HandleAsync(
            setup.AdminId,
            first.Id,
            new SearchBusinessFilesQuery(Page: 2, PageSize: 2),
            CancellationToken.None);
        Assert.Equal(4, firstPage.TotalCount);
        Assert.Equal(2, firstPage.Items.Count);
        Assert.Equal(2, secondPage.Items.Count);
        Assert.Empty(firstPage.Items.Select(item => item.Id).Intersect(
            secondPage.Items.Select(item => item.Id)));

        var isolatedSearch = await searchHandler.HandleAsync(
            setup.AdminId,
            second.Id,
            new SearchBusinessFilesQuery(Term: "sample"),
            CancellationToken.None);
        Assert.Empty(isolatedSearch.Items);

        await Assert.ThrowsAsync<DomainValidationException>(
            () => searchHandler.HandleAsync(
                setup.AdminId,
                first.Id,
                new SearchBusinessFilesQuery(Term: new string('x', 101)),
                CancellationToken.None));
        await Assert.ThrowsAsync<DomainValidationException>(
            () => searchHandler.HandleAsync(
                setup.AdminId,
                first.Id,
                new SearchBusinessFilesQuery(
                    SentFrom: new DateOnly(2026, 10, 21),
                    SentTo: new DateOnly(2026, 10, 20)),
                CancellationToken.None));
        await Assert.ThrowsAsync<DomainValidationException>(
            () => searchHandler.HandleAsync(
                setup.AdminId,
                first.Id,
                new SearchBusinessFilesQuery(Page: 0),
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
            Stream stream = new MemoryStream(_files[storageKey], writable: false);
            return Task.FromResult(stream);
        }

        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
        {
            _files.Remove(storageKey);
            return Task.CompletedTask;
        }
    }
}

