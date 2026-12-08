using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Documents;
using AccountingOffice.Application.Notifications;
using AccountingOffice.Application.Portal;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Notifications;
using AccountingOffice.Domain.ServiceRequests;
using AccountingOffice.Infrastructure.Persistence;
using AccountingOffice.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class ClientDocumentFlowTests
{
    private const string DefaultConnection =
        "Host=localhost;Port=5432;Database=accounting_test;Username=accounting;Password=accounting";

    [Fact]
    public async Task Upload_classification_version_delivery_and_isolation_are_enforced()
    {
        await using var dbContext = CreateDbContext();
        await dbContext.Database.EnsureDeletedAsync();
        await dbContext.Database.MigrateAsync();

        var offices = new OfficeRepository(dbContext);
        var members = new TeamMemberRepository(dbContext);
        var clients = new ClientRepository(dbContext);
        var audit = new AuditRepository(dbContext);
        var clock = new FixedClock();
        var bootstrap = new BootstrapOfficeHandler(
            offices,
            members,
            audit,
            new FakeIdentityProvisioner(),
            dbContext,
            clock);
        var setup = await bootstrap.HandleAsync(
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
        var addContact = new AddClientContactHandler(clients, members, audit, dbContext, clock);
        first = await AddContactAsync(addContact, setup.AdminId, first.Id, "first@example.com");
        second = await AddContactAsync(addContact, setup.AdminId, second.Id, "second@example.com");
        var firstContact = first.Contacts.Single();
        var secondContact = second.Contacts.Single();

        var repository = new ClientDocumentRepository(dbContext);
        var notificationRepository = new InternalNotificationRepository(dbContext);
        var storage = new FakeDocumentStorage();
        var uploadPortal = new UploadPortalDocumentHandler(
            clients,
            repository,
            storage,
            new InternalNotificationPublisher(notificationRepository),
            dbContext,
            clock);
        var document = await uploadPortal.HandleAsync(
            new UploadPortalDocumentCommand(
                first.Id,
                firstContact.Id,
                "Documento fiscal",
                ClientDocumentCategory.Other,
                new DateOnly(2026, 10, 18),
                Upload("original.pdf", "%PDF-1.7 original")),
            CancellationToken.None);
        Assert.Single(document.Versions);
        var notification = Assert.Single(
            await notificationRepository.ListRecentAsync(
                first.OfficeId,
                setup.AdminId,
                [first.Id],
                10,
                CancellationToken.None));
        Assert.Equal(InternalNotificationType.DocumentUploaded, notification.Type);
        Assert.Equal(document.Id, notification.ReferenceId);

        var listPortal = new ListPortalDocumentsHandler(clients, offices, repository);
        Assert.Single(
            await listPortal.HandleAsync(first.Id, firstContact.Id, CancellationToken.None));
        Assert.Empty(
            await listPortal.HandleAsync(second.Id, secondContact.Id, CancellationToken.None));
        var portalDashboardHandler = new GetPortalDashboardHandler(
            new ListPortalServiceRequestsHandler(
                clients,
                offices,
                new ServiceRequestRepository(dbContext)),
            listPortal);
        var dashboardBeforeDelivery = await portalDashboardHandler.HandleAsync(
            first.Id,
            firstContact.Id,
            CancellationToken.None);
        Assert.Equal(1, dashboardBeforeDelivery.DocumentsInProgress);
        Assert.Equal(0, dashboardBeforeDelivery.DeliveredDocuments);
        Assert.Equal(document.Id, Assert.Single(dashboardBeforeDelivery.Documents).Id);

        var requestRepository = new ServiceRequestRepository(dbContext);
        var request = await new OpenServiceRequestHandler(
            clients,
            offices,
            requestRepository,
            new InternalNotificationPublisher(notificationRepository),
            dbContext,
            clock).HandleAsync(
                new OpenServiceRequestCommand(
                    first.Id,
                    firstContact.Id,
                    ServiceRequestType.Document,
                    ServiceRequestPriority.Normal,
                    "Conferir documento fiscal",
                    "Relacionar o documento fiscal a este atendimento."),
                CancellationToken.None);
        var linkHandler = new LinkRequestDocumentHandler(
            clients,
            members,
            requestRepository,
            repository,
            new InternalNotificationPublisher(notificationRepository),
            dbContext,
            clock);
        request = await linkHandler.LinkPortalAsync(
            new LinkPortalRequestDocumentCommand(
                first.Id,
                firstContact.Id,
                request.Id,
                document.Id),
            CancellationToken.None);
        var activeLink = Assert.Single(request.DocumentLinks, link => link.UnlinkedAt is null);
        Assert.Equal(ServiceRequestDocumentRole.Supporting, activeLink.Role);
        Assert.Contains(
            request.Activities,
            activity => activity.Type == ServiceRequestActivityType.DocumentLinked
                && activity.RelatedDocumentId == document.Id);
        var linkNotification = Assert.Single(
            await notificationRepository.ListRecentAsync(
                first.OfficeId,
                setup.AdminId,
                [first.Id],
                10,
                CancellationToken.None),
            item => item.Type == InternalNotificationType.RequestDocumentLinked);
        Assert.Equal(
            "Documento vinculado a uma solicitação",
            InternalNotificationSnapshotFactory.Create(
                linkNotification,
                first.LegalName).Title);
        await Assert.ThrowsAsync<DomainAuthorizationException>(
            () => linkHandler.LinkPortalAsync(
                new LinkPortalRequestDocumentCommand(
                    second.Id,
                    secondContact.Id,
                    request.Id,
                    document.Id),
                CancellationToken.None));

        request = await linkHandler.UnlinkPortalAsync(
            new UnlinkPortalRequestDocumentCommand(
                first.Id,
                firstContact.Id,
                request.Id,
                document.Id),
            CancellationToken.None);
        Assert.All(request.DocumentLinks, link => Assert.NotNull(link.UnlinkedAt));
        Assert.Contains(
            request.Activities,
            activity => activity.Type == ServiceRequestActivityType.DocumentUnlinked
                && activity.RelatedDocumentId == document.Id);

        request = await linkHandler.LinkOfficeAsync(
            new LinkOfficeRequestDocumentCommand(
                setup.AdminId,
                first.Id,
                request.Id,
                document.Id,
                ServiceRequestDocumentRole.Deliverable),
            CancellationToken.None);
        Assert.Equal(
            ServiceRequestDocumentRole.Deliverable,
            Assert.Single(request.DocumentLinks, link => link.UnlinkedAt is null).Role);
        await Assert.ThrowsAsync<DomainAuthorizationException>(
            () => linkHandler.UnlinkPortalAsync(
                new UnlinkPortalRequestDocumentCommand(
                    first.Id,
                    firstContact.Id,
                    request.Id,
                    document.Id),
                CancellationToken.None));
        await linkHandler.UnlinkOfficeAsync(
            new UnlinkOfficeRequestDocumentCommand(
                setup.AdminId,
                first.Id,
                request.Id,
                document.Id),
            CancellationToken.None);

        var persistedLink = await dbContext.ServiceRequestDocumentLinks.FirstAsync();
        dbContext.Entry(persistedLink).Property(item => item.Role).CurrentValue =
            ServiceRequestDocumentRole.Requested;
        await Assert.ThrowsAsync<InvalidOperationException>(() => dbContext.SaveChangesAsync());
        dbContext.Entry(persistedLink).State = EntityState.Unchanged;

        var download = new DownloadClientDocumentHandler(clients, offices, members, repository, storage);
        await Assert.ThrowsAsync<DomainAuthorizationException>(
            () => download.HandlePortalAsync(
                second.Id,
                secondContact.Id,
                document.Id,
                document.Versions.Single().Id,
                CancellationToken.None));

        var classify = new ClassifyClientDocumentHandler(
            clients,
            members,
            repository,
            dbContext,
            clock);
        document = await classify.HandleAsync(
            new ClassifyClientDocumentCommand(
                setup.AdminId,
                first.Id,
                document.Id,
                "Guia fiscal de outubro",
                ClientDocumentCategory.Fiscal,
                new DateOnly(2026, 10, 1)),
            CancellationToken.None);
        Assert.Equal(ClientDocumentStatus.UnderReview, document.Status);

        var uploadOffice = new UploadOfficeDocumentVersionHandler(
            clients,
            members,
            repository,
            storage,
            dbContext,
            clock);
        document = await uploadOffice.HandleAsync(
            new UploadOfficeDocumentVersionCommand(
                setup.AdminId,
                first.Id,
                document.Id,
                Upload("guia-processada.pdf", "%PDF-1.7 processed")),
            CancellationToken.None);
        var secondVersion = document.Versions.Single(version => version.Number == 2);
        var beforeDelivery = Assert.Single(
            await listPortal.HandleAsync(first.Id, firstContact.Id, CancellationToken.None));
        Assert.Single(beforeDelivery.Versions);
        await Assert.ThrowsAsync<DomainAuthorizationException>(
            () => download.HandlePortalAsync(
                first.Id,
                firstContact.Id,
                document.Id,
                secondVersion.Id,
                CancellationToken.None));

        var completeReview = new CompleteClientDocumentReviewHandler(
            clients,
            members,
            repository,
            dbContext,
            clock);
        document = await completeReview.HandleAsync(
            new CompleteClientDocumentReviewCommand(
                setup.AdminId,
                first.Id,
                document.Id),
            CancellationToken.None);
        Assert.Equal(ClientDocumentStatus.ReadyForDelivery, document.Status);

        var deliver = new DeliverClientDocumentHandler(
            clients,
            members,
            repository,
            dbContext,
            clock);
        document = await deliver.HandleAsync(
            new DeliverClientDocumentCommand(setup.AdminId, first.Id, document.Id),
            CancellationToken.None);
        Assert.Equal(secondVersion.Id, document.DeliveredVersionId);
        var afterDelivery = Assert.Single(
            await listPortal.HandleAsync(first.Id, firstContact.Id, CancellationToken.None));
        Assert.Equal(2, afterDelivery.Versions.Count);
        var dashboardAfterDelivery = await portalDashboardHandler.HandleAsync(
            first.Id,
            firstContact.Id,
            CancellationToken.None);
        Assert.Equal(0, dashboardAfterDelivery.DocumentsInProgress);
        Assert.Equal(1, dashboardAfterDelivery.DeliveredDocuments);
        Assert.Equal(document.Id, Assert.Single(dashboardAfterDelivery.Documents).Id);
        var deliveredFile = await download.HandlePortalAsync(
            first.Id,
            firstContact.Id,
            document.Id,
            secondVersion.Id,
            CancellationToken.None);
        Assert.Equal("guia-processada.pdf", deliveredFile.FileName);
        await deliveredFile.Content.DisposeAsync();

        var quickDelivery = await new UploadOfficeRequestDocumentHandler(
            clients,
            members,
            requestRepository,
            repository,
            storage,
            dbContext,
            clock).HandleAsync(
                new UploadOfficeRequestDocumentCommand(
                    setup.AdminId,
                    first.Id,
                    request.Id,
                    "Relatório final",
                    ClientDocumentCategory.Accounting,
                    new DateOnly(2026, 10, 1),
                    Upload("relatorio-final.pdf", "%PDF-1.7 final report")),
                CancellationToken.None);
        Assert.Equal(ClientDocumentStatus.Delivered, quickDelivery.Document.Status);
        Assert.Equal(
            quickDelivery.Document.Versions.Single().Id,
            quickDelivery.Document.DeliveredVersionId);
        Assert.Equal(
            ServiceRequestDocumentRole.Deliverable,
            Assert.Single(
                quickDelivery.Request.DocumentLinks,
                link => link.UnlinkedAt is null).Role);
        Assert.Contains(
            quickDelivery.Request.Activities,
            activity => activity.Type == ServiceRequestActivityType.DocumentLinked
                && activity.RelatedDocumentId == quickDelivery.Document.Id);
        var portalQuickDelivery = Assert.Single(
            await listPortal.HandleAsync(first.Id, firstContact.Id, CancellationToken.None),
            item => item.Id == quickDelivery.Document.Id);
        Assert.Single(portalQuickDelivery.Versions);
        var quickDownload = await download.HandlePortalAsync(
            first.Id,
            firstContact.Id,
            quickDelivery.Document.Id,
            portalQuickDelivery.Versions.Single().Id,
            CancellationToken.None);
        Assert.Equal("relatorio-final.pdf", quickDownload.FileName);
        await quickDownload.Content.DisposeAsync();

        var persistedVersion = await dbContext.ClientDocumentVersions.FirstAsync();
        dbContext.Entry(persistedVersion)
            .Property(item => item.OriginalFileName)
            .CurrentValue = "alterado.pdf";
        await Assert.ThrowsAsync<InvalidOperationException>(() => dbContext.SaveChangesAsync());
    }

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
                new DateOnly(2026, 10, 18)),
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

    private static ClientDocumentUpload Upload(string name, string content) =>
        new(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(content)), name, "application/pdf");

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
        private DateTimeOffset _now = new(2026, 10, 18, 18, 0, 0, TimeSpan.Zero);
        public DateTimeOffset UtcNow => _now = _now.AddSeconds(1);
        public DateOnly Today(string timezone) => new(2026, 10, 18);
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

    private sealed class FakeDocumentStorage : IClientDocumentStorage
    {
        private readonly Dictionary<string, byte[]> _files = [];

        public async Task<StoredClientDocumentData> SaveAsync(
            Stream content,
            string originalFileName,
            string declaredContentType,
            CancellationToken cancellationToken)
        {
            await using var target = new MemoryStream();
            await content.CopyToAsync(target, cancellationToken);
            var bytes = target.ToArray();
            var key = $"test/{Guid.NewGuid():N}.pdf";
            _files[key] = bytes;
            return new StoredClientDocumentData(
                key,
                originalFileName,
                "application/pdf",
                bytes.Length,
                Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))
                    .ToLowerInvariant());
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
