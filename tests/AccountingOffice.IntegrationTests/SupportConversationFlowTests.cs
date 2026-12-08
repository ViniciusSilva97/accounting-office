using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Notifications;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Application.Support;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Notifications;
using AccountingOffice.Domain.Offices;
using AccountingOffice.Domain.ServiceRequests;
using AccountingOffice.Domain.Support;
using AccountingOffice.Infrastructure.Persistence;
using AccountingOffice.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class SupportConversationFlowTests
{
    private const string DefaultConnection =
        "Host=localhost;Port=5432;Database=accounting_test;Username=accounting;Password=accounting";

    [Fact]
    public async Task Client_and_office_exchange_audited_messages_and_isolation_is_enforced()
    {
        await using var dbContext = CreateDbContext();
        await dbContext.Database.EnsureDeletedAsync();
        await dbContext.Database.MigrateAsync();

        var offices = new OfficeRepository(dbContext);
        var members = new TeamMemberRepository(dbContext);
        var clients = new ClientRepository(dbContext);
        var audit = new AuditRepository(dbContext);
        var requests = new ServiceRequestRepository(dbContext);
        var documents = new ClientDocumentRepository(dbContext);
        var conversations = new SupportConversationRepository(dbContext);
        var notifications = new InternalNotificationRepository(dbContext);
        var notificationPublisher = new InternalNotificationPublisher(notifications);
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

        var client = await new RegisterClientHandler(
            clients,
            members,
            audit,
            dbContext,
            clock).HandleAsync(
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
                    new DateOnly(2026, 10, 26)),
                CancellationToken.None);
        client = await new AddClientContactHandler(
            clients,
            members,
            audit,
            dbContext,
            clock).HandleAsync(
                new AddClientContactCommand(
                    setup.AdminId,
                    client.Id,
                    "Maria Financeiro",
                    "maria@example.com",
                    "31988888888",
                    ClientContactRole.Finance),
                CancellationToken.None);
        var contactId = client.Contacts.Single().Id;

        var otherClient = await new RegisterClientHandler(
            clients,
            members,
            audit,
            dbContext,
            clock).HandleAsync(
                new RegisterClientCommand(
                    setup.AdminId,
                    null,
                    EntityType.Company,
                    "98.765.432/0001-99",
                    "Outro Cliente Ltda",
                    "Outro Cliente",
                    ServiceScope.Services,
                    "outro-cliente@example.com",
                    "31977777777",
                    new DateOnly(2026, 10, 26)),
                CancellationToken.None);
        otherClient = await new AddClientContactHandler(
            clients,
            members,
            audit,
            dbContext,
            clock).HandleAsync(
                new AddClientContactCommand(
                    setup.AdminId,
                    otherClient.Id,
                    "Outro Contato",
                    "outro-contato@example.com",
                    "31966666666",
                    ClientContactRole.Owner),
                CancellationToken.None);
        var otherContactId = otherClient.Contacts.Single().Id;

        var outsideOffice = new Office(
            "Escritório Isolado Ltda",
            "Escritório Isolado",
            "11.222.333/0001-34",
            "isolado@example.com",
            clock.UtcNow);
        var outsideMember = new TeamMember(
            outsideOffice.Id,
            "contador-isolado@example.com",
            "Contador Isolado",
            TeamRole.Accountant,
            clock.UtcNow);
        await dbContext.Offices.AddAsync(outsideOffice);
        await dbContext.TeamMembers.AddAsync(outsideMember);
        await dbContext.SaveChangesAsync();

        var request = await new OpenServiceRequestHandler(
            clients,
            offices,
            requests,
            notificationPublisher,
            dbContext,
            clock).HandleAsync(
                new OpenServiceRequestCommand(
                    client.Id,
                    contactId,
                    ServiceRequestType.Accounting,
                    ServiceRequestPriority.Normal,
                    "Fechamento mensal",
                    "Conferir os lançamentos."),
                CancellationToken.None);

        var opened = await new OpenSupportConversationHandler(
            clients,
            requests,
            documents,
            conversations,
            notificationPublisher,
            dbContext,
            clock).HandleAsync(
                new OpenSupportConversationCommand(
                    client.Id,
                    contactId,
                    "Dúvida sobre o fechamento",
                    "O documento foi recebido?",
                    request.Id,
                    null),
                CancellationToken.None);

        Assert.Equal(SupportConversationStatus.WaitingOffice, opened.Status);
        Assert.Equal(request.Id, opened.RelatedServiceRequestId);
        Assert.Single(
            await new ListPortalSupportConversationsHandler(
                clients,
                conversations).HandleAsync(
                    client.Id,
                    contactId,
                    CancellationToken.None));
        Assert.Single(
            await new ListClientSupportConversationsHandler(
                clients,
                members,
                conversations).HandleAsync(
                    setup.AdminId,
                    client.Id,
                    CancellationToken.None));

        await Assert.ThrowsAsync<DomainAuthorizationException>(
            () => new ListPortalSupportConversationsHandler(
                clients,
                conversations).HandleAsync(
                    client.Id,
                    otherContactId,
                    CancellationToken.None));
        await Assert.ThrowsAsync<DomainAuthorizationException>(
            () => new AddPortalSupportMessageHandler(
                clients,
                conversations,
                notificationPublisher,
                dbContext,
                clock).HandleAsync(
                    new AddPortalSupportMessageCommand(
                        otherClient.Id,
                        otherContactId,
                        opened.Id,
                        "Tentativa de acesso cruzado."),
                    CancellationToken.None));
        await Assert.ThrowsAsync<DomainAuthorizationException>(
            () => new OpenSupportConversationHandler(
                clients,
                requests,
                documents,
                conversations,
                notificationPublisher,
                dbContext,
                clock).HandleAsync(
                    new OpenSupportConversationCommand(
                        otherClient.Id,
                        otherContactId,
                        "Vínculo indevido",
                        "Tentativa de relacionar solicitação alheia.",
                        request.Id,
                        null),
                    CancellationToken.None));
        await Assert.ThrowsAsync<DomainAuthorizationException>(
            () => new ListClientSupportConversationsHandler(
                clients,
                members,
                conversations).HandleAsync(
                    outsideMember.Id,
                    client.Id,
                    CancellationToken.None));
        await Assert.ThrowsAsync<DomainAuthorizationException>(
            () => new AddOfficeSupportMessageHandler(
                clients,
                members,
                conversations,
                dbContext,
                clock).HandleAsync(
                    new AddOfficeSupportMessageCommand(
                        outsideMember.Id,
                        client.Id,
                        opened.Id,
                        "Tentativa de resposta externa."),
                    CancellationToken.None));

        var officeReply = await new AddOfficeSupportMessageHandler(
            clients,
            members,
            conversations,
            dbContext,
            clock).HandleAsync(
                new AddOfficeSupportMessageCommand(
                    setup.AdminId,
                    client.Id,
                    opened.Id,
                    "Sim, estamos conferindo."),
                CancellationToken.None);
        Assert.Equal(SupportConversationStatus.WaitingClient, officeReply.Status);

        var clientReply = await new AddPortalSupportMessageHandler(
            clients,
            conversations,
            notificationPublisher,
            dbContext,
            clock).HandleAsync(
                new AddPortalSupportMessageCommand(
                    client.Id,
                    contactId,
                    opened.Id,
                    "Perfeito, obrigado."),
                CancellationToken.None);
        Assert.Equal(SupportConversationStatus.WaitingOffice, clientReply.Status);

        var statusHandler = new SetSupportConversationClosedHandler(
            clients,
            members,
            conversations,
            dbContext,
            clock);
        var closed = await statusHandler.HandleAsync(
            new SetSupportConversationClosedCommand(
                setup.AdminId,
                client.Id,
                opened.Id,
                true),
            CancellationToken.None);
        Assert.Equal(SupportConversationStatus.Closed, closed.Status);
        var reopened = await statusHandler.HandleAsync(
            new SetSupportConversationClosedCommand(
                setup.AdminId,
                client.Id,
                opened.Id,
                false),
            CancellationToken.None);
        Assert.Equal(SupportConversationStatus.WaitingOffice, reopened.Status);

        Assert.Equal(
            1,
            await dbContext.InternalNotifications.CountAsync(
                item => item.Type == InternalNotificationType.SupportConversationOpened));
        Assert.Equal(
            1,
            await dbContext.InternalNotifications.CountAsync(
                item => item.Type == InternalNotificationType.SupportMessageAdded));

        var entry = await dbContext.SupportConversationEntries.FirstAsync();
        dbContext.Entry(entry).Property(item => item.Message).CurrentValue = "alterado";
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

    private sealed class FixedClock : IApplicationClock
    {
        private DateTimeOffset _now =
            new(2026, 10, 26, 12, 0, 0, TimeSpan.Zero);

        public DateTimeOffset UtcNow => _now = _now.AddSeconds(1);

        public DateOnly Today(string timezone) => new(2026, 10, 26);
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
