using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Notifications;
using AccountingOffice.Application.Documents;
using AccountingOffice.Application.Portal;
using AccountingOffice.Application.Search;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.BusinessFiles;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Notifications;
using AccountingOffice.Domain.Offices;
using AccountingOffice.Domain.ServiceRequests;
using AccountingOffice.Infrastructure.Persistence;
using AccountingOffice.Infrastructure.Persistence.Repositories;
using AccountingOffice.Infrastructure.Search;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class VerticalFlowTests
{
    private const string DefaultConnection =
        "Host=localhost;Port=5432;Database=accounting_test;Username=accounting;Password=accounting";

    [Fact]
    public async Task Full_flow_is_transactional_audited_and_activates_client()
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
        var client = await register.HandleAsync(
            new RegisterClientCommand(
                setup.AdminId,
                null,
                EntityType.Company,
                "12.345.678/0001-95",
                "Cliente Exemplo Ltda",
                "Cliente Exemplo",
                ServiceScope.Mixed,
                "cliente@example.com",
                "31999999999",
                new DateOnly(2026, 10, 14)),
            CancellationToken.None);

        Assert.Equal(6, client.OnboardingTasks.Count);
        Assert.Equal(ClientStatus.Onboarding, client.Status);
        Assert.Contains(
            await dbContext.SearchIndexOutboxMessages.ToListAsync(),
            message => message.EntityType == AccountingOffice.Application.Search.SearchEntityType.Client
                && message.EntityId == client.Id);

        var addContact = new AddClientContactHandler(
            clients,
            members,
            audit,
            dbContext,
            clock);
        client = await addContact.HandleAsync(
            new AddClientContactCommand(
                setup.AdminId,
                client.Id,
                "Maria Financeiro",
                "maria.financeiro@example.com",
                "31977777777",
                ClientContactRole.Finance),
            CancellationToken.None);

        Assert.Single(client.Contacts);
        Assert.Equal(
            1,
            await dbContext.AuditEvents.CountAsync(
                item => item.ClientId == client.Id && item.Action == "client.contact_added"));

        var requestRepository = new ServiceRequestRepository(dbContext);
        var notificationRepository = new InternalNotificationRepository(dbContext);
        var openRequest = new OpenServiceRequestHandler(
            clients,
            offices,
            requestRepository,
            new InternalNotificationPublisher(notificationRepository),
            dbContext,
            clock);
        var serviceRequest = await openRequest.HandleAsync(
            new OpenServiceRequestCommand(
                client.Id,
                client.Contacts.Single().Id,
                ServiceRequestType.Payroll,
                ServiceRequestPriority.Normal,
                "Folha mensal",
                "Processar a folha de outubro."),
            CancellationToken.None);
        Assert.Single(serviceRequest.Activities);

        var mentionedColleague = new TeamMember(
            client.OfficeId,
            "colega@example.com",
            "Colega do escritório",
            TeamRole.Admin,
            clock.UtcNow);
        var unauthorizedColleague = new TeamMember(
            client.OfficeId,
            "sem-acesso@example.com",
            "Colega sem acesso",
            TeamRole.Accountant,
            clock.UtcNow);
        var otherOffice = new Office(
            "Outro escritório fictício", null, "11.111.111/0001-11",
            "outro@example.com", clock.UtcNow);
        await offices.AddAsync(otherOffice, CancellationToken.None);
        var foreignColleague = new TeamMember(
            otherOffice.Id, "externo@example.com", "Administrador de outro escritório",
            TeamRole.Admin, clock.UtcNow);
        var inactiveColleague = new TeamMember(
            client.OfficeId, "inativo@example.com", "Administrador inativo",
            TeamRole.Admin, clock.UtcNow);
        await members.AddAsync(foreignColleague, CancellationToken.None);
        await members.AddAsync(inactiveColleague, CancellationToken.None);
        // Fixture de estado persistido: ainda não há caso de uso de desativação de equipe.
        dbContext.Entry(inactiveColleague).Property(member => member.IsActive).CurrentValue = false;
        await members.AddAsync(mentionedColleague, CancellationToken.None);
        await members.AddAsync(unauthorizedColleague, CancellationToken.None);
        await dbContext.SaveChangesAsync();
        var mentionCandidates = await new ListRequestMentionCandidatesHandler(
            clients,
            members).HandleAsync(
                setup.AdminId,
                client.Id,
                CancellationToken.None);
        Assert.Contains(
            mentionCandidates,
            member => member.Id == mentionedColleague.Id && member.CanMention);
        Assert.Contains(
            mentionCandidates,
            member => member.Id == setup.AdminId && !member.CanMention);
        Assert.DoesNotContain(
            mentionCandidates,
            member => member.Id == unauthorizedColleague.Id);

        Assert.DoesNotContain(mentionCandidates, member => member.Id == foreignColleague.Id);
        Assert.DoesNotContain(mentionCandidates, member => member.Id == inactiveColleague.Id);
        foreach (var deniedActor in new[] { foreignColleague, inactiveColleague, unauthorizedColleague })
        {
            await Assert.ThrowsAsync<DomainAuthorizationException>(
                () => new ListRequestMentionCandidatesHandler(clients, members).HandleAsync(
                    deniedActor.Id, client.Id, CancellationToken.None));
        }

        var activitiesBeforeRejectedMentions = await dbContext.ServiceRequestActivities.CountAsync();
        var notificationsBeforeRejectedMentions = await dbContext.InternalNotifications.CountAsync();
        var addOfficeComment = new AddOfficeRequestCommentHandler(
            clients,
            members,
            requestRepository,
            new InternalNotificationPublisher(notificationRepository),
            dbContext,
            clock);
        await Assert.ThrowsAsync<DomainValidationException>(
            () => addOfficeComment.HandleAsync(
                new AddOfficeRequestCommentCommand(
                    setup.AdminId,
                    client.Id,
                    serviceRequest.Id,
                    "Menção ao próprio autor.",
                    setup.AdminId),
                CancellationToken.None));
        await Assert.ThrowsAsync<DomainAuthorizationException>(
            () => addOfficeComment.HandleAsync(
                new AddOfficeRequestCommentCommand(
                    setup.AdminId,
                    client.Id,
                    serviceRequest.Id,
                    "Menção a membro sem acesso.",
                    unauthorizedColleague.Id),
                CancellationToken.None));
        foreach (var deniedRecipient in new[] { foreignColleague, inactiveColleague })
        {
            await Assert.ThrowsAsync<DomainAuthorizationException>(
                () => addOfficeComment.HandleAsync(
                    new AddOfficeRequestCommentCommand(
                        setup.AdminId, client.Id, serviceRequest.Id,
                        "Esta tentativa não deve ser persistida.", deniedRecipient.Id),
                    CancellationToken.None));
        }

        await Assert.ThrowsAsync<DomainNotFoundException>(
            () => addOfficeComment.HandleAsync(
                new AddOfficeRequestCommentCommand(
                    setup.AdminId, client.Id, serviceRequest.Id,
                    "Destinatário inexistente.", Guid.NewGuid()),
                CancellationToken.None));
        // Uma gravação posterior não pode salvar efeitos pendentes das tentativas recusadas.
        await dbContext.SaveChangesAsync();
        Assert.Equal(activitiesBeforeRejectedMentions,
            await dbContext.ServiceRequestActivities.CountAsync());
        Assert.Equal(notificationsBeforeRejectedMentions,
            await dbContext.InternalNotifications.CountAsync());

        serviceRequest = await addOfficeComment.HandleAsync(
            new AddOfficeRequestCommentCommand(
                setup.AdminId,
                client.Id,
                serviceRequest.Id,
                "Confira os documentos recebidos.",
                mentionedColleague.Id),
            CancellationToken.None);
        var mentionActivity = serviceRequest.Activities.Last();
        Assert.Equal(mentionedColleague.Id, mentionActivity.MentionedTeamMemberId);
        var mentionNotification = Assert.Single(
            await dbContext.InternalNotifications
                .Where(item => item.RecipientId == mentionedColleague.Id)
                .ToListAsync());
        Assert.Equal(InternalNotificationType.ServiceRequestMentioned, mentionNotification.Type);
        Assert.Equal(serviceRequest.Id, mentionNotification.ReferenceId);
        Assert.Equal(client.OfficeId, mentionNotification.OfficeId);
        Assert.Equal(client.Id, mentionNotification.ClientId);
        var persistedMention = await dbContext.ServiceRequestActivities.AsNoTracking()
            .SingleAsync(item => item.RequestId == serviceRequest.Id
                && item.MentionedTeamMemberId == mentionedColleague.Id);
        Assert.Equal("Confira os documentos recebidos.", persistedMention.Message);

        var searchableBusinessFile = BusinessFile.Create(
            client.OfficeId,
            client.Id,
            BusinessFileActorKind.OfficeMember,
            setup.AdminId,
            StoredFile("nota-outubro.xml", "fiscal-search"),
            clock.UtcNow);
        searchableBusinessFile.Queue(clock.UtcNow);
        var searchableAnalysis = searchableBusinessFile.BeginAnalysis(
            "NFeXmlBusinessFileHandler",
            "1.3.0",
            clock.UtcNow);
        searchableBusinessFile.CompleteAnalysis(
            searchableAnalysis.Id,
            "NF-e",
            "4.00",
            [],
            clock.UtcNow);
        await dbContext.BusinessFiles.AddAsync(searchableBusinessFile);
        await dbContext.SaveChangesAsync();

        var projectionSource = new SearchProjectionSource(dbContext);
        var projected = await projectionSource.ReadAllAsync(CancellationToken.None);
        var clientProjection = Assert.Single(
            projected,
            item => item.EntityType == SearchEntityType.Client.ToString());
        Assert.Equal(client.Id.ToString("D"), clientProjection.EntityId);
        Assert.Contains(client.TaxId, clientProjection.Keywords);
        Assert.DoesNotContain(':', clientProjection.Id);
        var requestProjection = Assert.Single(
            projected,
            item => item.EntityType == SearchEntityType.ServiceRequest.ToString());
        Assert.Equal(serviceRequest.Id.ToString("D"), requestProjection.EntityId);
        Assert.DoesNotContain(serviceRequest.Description, requestProjection.Keywords);
        var businessFileProjection = Assert.Single(
            projected,
            item => item.EntityType == SearchEntityType.BusinessFile.ToString());
        Assert.Contains("Arquivo fiscal", businessFileProjection.Subtitle);
        Assert.Contains("nota fiscal eletrônica", businessFileProjection.Keywords);
        Assert.Contains("modelo 55", businessFileProjection.Keywords);
        Assert.Contains("leiaute 4.00", businessFileProjection.Keywords);
        Assert.DoesNotContain(searchableBusinessFile.Sha256, businessFileProjection.Keywords);

        var selectedProjection = Assert.Single(
            await projectionSource.ReadAsync(
                [new SearchEntityReference(SearchEntityType.ServiceRequest, serviceRequest.Id)],
                CancellationToken.None));
        Assert.Equal(serviceRequest.Title, selectedProjection.Title);
        Assert.Empty(
            await projectionSource.ReadAsync(
                [new SearchEntityReference(SearchEntityType.BusinessFile, Guid.NewGuid())],
                CancellationToken.None));

        var listNotifications = new ListInternalNotificationsHandler(
            notificationRepository,
            clients,
            members);
        var staleQueuedAt = clock.UtcNow.AddMinutes(-11);
        var queuedBusinessFile = BusinessFile.Create(
            client.OfficeId,
            client.Id,
            BusinessFileActorKind.OfficeMember,
            setup.AdminId,
            StoredFile("queue.xml", "queued"),
            staleQueuedAt);
        queuedBusinessFile.Queue(staleQueuedAt);
        var staleProcessingAt = clock.UtcNow.AddMinutes(-31);
        var processingBusinessFile = BusinessFile.Create(
            client.OfficeId,
            client.Id,
            BusinessFileActorKind.OfficeMember,
            setup.AdminId,
            StoredFile("processing.xml", "processing"),
            staleProcessingAt);
        processingBusinessFile.Queue(staleProcessingAt);
        processingBusinessFile.BeginAnalysis(
            "GenericXmlBusinessFileHandler",
            "1.0.0",
            staleProcessingAt);
        var failedBusinessFile = BusinessFile.Create(
            client.OfficeId,
            client.Id,
            BusinessFileActorKind.OfficeMember,
            setup.AdminId,
            StoredFile("attention.xml", "failed"),
            clock.UtcNow);
        failedBusinessFile.Queue(clock.UtcNow);
        var failedAnalysis = failedBusinessFile.BeginAnalysis(
            "BusinessFileSafeReadHandler",
            "1.0.0",
            clock.UtcNow);
        failedBusinessFile.FailAnalysis(
            failedAnalysis.Id,
            "O arquivo não pôde ser aberto para análise com segurança.",
            clock.UtcNow);
        await dbContext.BusinessFiles.AddRangeAsync(
            queuedBusinessFile,
            processingBusinessFile,
            failedBusinessFile);
        await dbContext.SaveChangesAsync();
        var businessFileRepository = new BusinessFileRepository(dbContext);
        var dashboard = await new GetOperationsDashboardHandler(
            clients,
            members,
            requestRepository,
            new ClientDocumentRepository(dbContext),
            businessFileRepository,
            notificationRepository,
            listNotifications,
            clock).HandleAsync(setup.AdminId, CancellationToken.None);
        var notification = Assert.Single(dashboard.Notifications);
        Assert.Equal(1, dashboard.UnreadNotifications);
        Assert.Equal(1, dashboard.ActiveRequests);
        Assert.Equal(1, dashboard.QueuedBusinessFiles);
        Assert.Equal(1, dashboard.ProcessingBusinessFiles);
        Assert.Equal(1, dashboard.FailedBusinessFiles);
        Assert.Equal(1, dashboard.StaleQueuedBusinessFiles);
        Assert.Equal(1, dashboard.StaleProcessingBusinessFiles);
        Assert.Equal(staleQueuedAt, dashboard.OldestQueuedAt);
        Assert.Equal(BusinessFileQueueHealth.Stalled, dashboard.BusinessFileQueueHealth);
        Assert.Equal(3, dashboard.BusinessFiles.Count);
        Assert.All(
            dashboard.BusinessFiles.Where(file =>
                file.Status is BusinessFileStatus.Queued or BusinessFileStatus.Processing),
            file => Assert.True(file.IsStale));
        var dashboardPage = new global::AccountingOffice.Api.Pages.DashboardModel(null!, null!, null!, null!, null!);
        Assert.Contains("mais de 10 minutos", dashboardPage.QueueHealthDescription(dashboard));
        Assert.Contains(
            "falha controlada",
            dashboardPage.QueueHealthDescription(
                dashboard with
                {
                    BusinessFileQueueHealth = BusinessFileQueueHealth.Attention,
                    StaleQueuedBusinessFiles = 0,
                    StaleProcessingBusinessFiles = 0,
                }));
        Assert.Contains(
            "Nenhum arquivo antigo",
            dashboardPage.QueueHealthDescription(
                dashboard with
                {
                    BusinessFileQueueHealth = BusinessFileQueueHealth.Normal,
                    FailedBusinessFiles = 0,
                    StaleQueuedBusinessFiles = 0,
                    StaleProcessingBusinessFiles = 0,
                }));
        Assert.Equal("notice", dashboardPage.QueueHealthCssClass(BusinessFileQueueHealth.Normal));
        Assert.Equal(
            "search-warning",
            dashboardPage.QueueHealthCssClass(BusinessFileQueueHealth.Stalled));
        Assert.Equal(
            "O arquivo não pôde ser aberto para análise com segurança.",
            dashboard.BusinessFiles.Single(
                file => file.Status == BusinessFileStatus.Failed).LastFailureSummary);
        Assert.Equal(serviceRequest.Id, notification.ReferenceId);

        var portalDashboard = await new GetPortalDashboardHandler(
            new ListPortalServiceRequestsHandler(clients, offices, requestRepository),
            new ListPortalDocumentsHandler(clients, offices, new ClientDocumentRepository(dbContext)))
            .HandleAsync(
                client.Id,
                client.Contacts.Single().Id,
                CancellationToken.None);
        Assert.Equal(1, portalDashboard.ActiveRequests);
        Assert.Equal(0, portalDashboard.WaitingClientRequests);
        Assert.Equal(serviceRequest.Id, Assert.Single(portalDashboard.Requests).Id);
        Assert.All(
            portalDashboard.Requests.SelectMany(request => request.Activities),
            activity => Assert.Null(activity.MentionedTeamMemberId));
        Assert.Empty(portalDashboard.Documents);

        await new MarkInternalNotificationReadHandler(
            notificationRepository,
            members,
            dbContext,
            clock).HandleAsync(
                new MarkInternalNotificationReadCommand(setup.AdminId, notification.Id),
                CancellationToken.None);
        Assert.Equal(
            0,
            await notificationRepository.CountUnreadAsync(
                client.OfficeId,
                setup.AdminId,
                [client.Id],
                CancellationToken.None));

        var triageRequest = new TriageServiceRequestHandler(
            clients,
            members,
            requestRepository,
            dbContext,
            clock);
        serviceRequest = await triageRequest.HandleAsync(
            new TriageServiceRequestCommand(
                setup.AdminId,
                client.Id,
                serviceRequest.Id,
                ServiceRequestStatus.InProgress,
                ServiceRequestPriority.High,
                new DateOnly(2026, 10, 20)),
            CancellationToken.None);
        Assert.Equal(ServiceRequestStatus.InProgress, serviceRequest.Status);
        Assert.Equal(3, serviceRequest.Activities.Count);

        serviceRequest = await new RequestServiceRequestApprovalHandler(
            clients,
            members,
            requestRepository,
            dbContext,
            clock).HandleAsync(
                new RequestServiceRequestApprovalCommand(
                    setup.AdminId,
                    client.Id,
                    serviceRequest.Id,
                    "Confirme o processamento da folha."),
                CancellationToken.None);
        Assert.Equal(ServiceRequestStatus.WaitingClient, serviceRequest.Status);
        portalDashboard = await new GetPortalDashboardHandler(
            new ListPortalServiceRequestsHandler(clients, offices, requestRepository),
            new ListPortalDocumentsHandler(clients, offices, new ClientDocumentRepository(dbContext)))
            .HandleAsync(
                client.Id,
                client.Contacts.Single().Id,
                CancellationToken.None);
        Assert.Equal(1, portalDashboard.WaitingClientRequests);
        Assert.Equal(
            ServiceRequestStatus.WaitingClient,
            Assert.Single(portalDashboard.Requests).Status);

        var activityToTamper = await dbContext.ServiceRequestActivities.FirstAsync(
            item => item.RequestId == serviceRequest.Id);
        dbContext.Entry(activityToTamper).Property(item => item.CurrentStatus).CurrentValue =
            ServiceRequestStatus.Cancelled;
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => dbContext.SaveChangesAsync());
        dbContext.Entry(activityToTamper).State = EntityState.Unchanged;

        var complete = new CompleteOnboardingTaskHandler(
            clients,
            members,
            audit,
            dbContext,
            clock);
        foreach (var task in client.OnboardingTasks)
        {
            client = await complete.HandleAsync(
                new CompleteOnboardingTaskCommand(setup.AdminId, client.Id, task.Id),
                CancellationToken.None);
        }

        Assert.Equal(ClientStatus.Active, client.Status);
        Assert.Equal(
            1,
            await dbContext.AuditEvents.CountAsync(
                item => item.ClientId == client.Id && item.Action == "client.registered"));
        Assert.Equal(
            6,
            await dbContext.AuditEvents.CountAsync(
                item => item.ClientId == client.Id
                    && item.Action == "onboarding.task_completed"));
        Assert.Equal(
            1,
            await dbContext.AuditEvents.CountAsync(
                item => item.ClientId == client.Id && item.Action == "client.activated"));

        var eventToTamper = await dbContext.AuditEvents.FirstAsync(
            item => item.ClientId == client.Id);
        dbContext.Entry(eventToTamper).Property(item => item.Action).CurrentValue = "tampered";
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => dbContext.SaveChangesAsync());
    }

    private static AccountingOfficeDbContext CreateDbContext()
    {
        var connection = Environment.GetEnvironmentVariable("TEST_DATABASE_CONNECTION")
            ?? DefaultConnection;
        var options = new DbContextOptionsBuilder<AccountingOfficeDbContext>()
            .UseNpgsql(connection)
            .Options;
        return new AccountingOfficeDbContext(options);
    }

    private static StoredBusinessFileData StoredFile(string name, string seed) =>
        new(
            $"test/{Guid.NewGuid():N}.xml",
            name,
            "application/xml",
            seed.Length,
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(seed))).ToLowerInvariant());

    private sealed class FixedClock : IApplicationClock
    {
        private DateTimeOffset _now =
            new(2026, 10, 15, 0, 0, 0, TimeSpan.Zero);

        public DateTimeOffset UtcNow => _now = _now.AddSeconds(1);

        public DateOnly Today(string timezone) => new(2026, 10, 14);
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
}
