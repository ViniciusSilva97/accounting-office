using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Routines;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Offices;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Domain.ServiceRequests;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Fiscal_routine_is_independent()
    {
        await using var s = await OfficeScenario.CreateAsync(withOtherClient: false);
        await VerifyFiscalRoutine(s.Factory, s.Admin, s.Colleague, s.ClientId, s.AdminId, s.MemberId);
    }

    [Fact]
    public async Task Fiscal_portfolio_is_independent()
    {
        await using var s = await OfficeScenario.CreateAsync(completedFiscal: true);
        await VerifyFiscalPortfolio(s.Factory, s.Admin, s.Colleague, s.ClientId);
    }

    [Fact]
    public async Task Assistant_is_independent()
    {
        await using var s = await OfficeScenario.CreateAsync(completedFiscal: true);
        await SeedUpcomingFiscalData(s.Factory, s.ClientId);
        await VerifyAssistant(s.Factory, s.Admin, s.Colleague, s.ClientId);
    }

    [Fact]
    public async Task Fiscal_history_is_independent()
    {
        await using var s = await OfficeScenario.CreateAsync(completedFiscal: true);
        await VerifyFiscalHistory(s.Factory, s.Admin, s.Colleague, s.ClientId);
    }

    [Fact]
    public async Task Fiscal_checklist_is_independent()
    {
        await using var s = await OfficeScenario.CreateAsync(completedFiscal: true);
        await VerifyFiscalChecklist(s.Factory, s.Admin, s.Colleague, s.ClientId, s.AdminId);
    }

    [Fact]
    public async Task Fiscal_generation_is_independent()
    {
        await using var s = await OfficeScenario.CreateAsync(completedFiscal: true);
        await VerifyFiscalGeneration(s.Factory, s.Admin, s.Colleague, s.ClientId, s.AdminId);
    }

    [Fact]
    public async Task Fiscal_delay_is_independent()
    {
        await using var s = await OfficeScenario.CreateAsync();
        await VerifyFiscalDelayJustifications(s.Factory, s.Admin, s.Colleague, s.ClientId, s.AdminId, s.MemberId);
    }

    [Fact]
    public async Task Fiscal_deadline_alerts_are_independent()
    {
        await using var s = await OfficeScenario.CreateAsync();
        await VerifyFiscalDeadlineAlerts(s.Factory, s.Admin, s.Colleague, s.ClientId, s.AdminId, s.MemberId);
    }

    [Fact]
    public async Task Fiscal_escalation_is_independent()
    {
        await using var s = await OfficeScenario.CreateAsync();
        await VerifyUnassignedFiscalAlerts(s.Factory, s.Admin, s.Colleague, s.ClientId, s.AdminId, s.MemberId);
    }

    [Fact]
    public async Task Live_communication_is_independent()
    {
        await using var s = await OfficeScenario.CreateAsync();
        await VerifyLive(s.Factory, s.Admin, s.Colleague, s.AdminId, s.MemberId, s.ClientId, s.ContactId);
    }

    [Fact]
    public async Task Access_lifecycle_is_independent()
    {
        await using var s = await OfficeScenario.CreateAsync(completedFiscal: true);
        await VerifyLifecycle(s.Factory, s.Admin, s.Colleague, s.AdminId, s.MemberId, s.ClientId, s.RequestId);
    }

    private sealed class OfficeScenario(AccountingOfficeApiFactory factory, HttpClient admin, HttpClient colleague,
        Guid adminId, Guid memberId, Guid clientId, Guid contactId, Guid requestId) : IAsyncDisposable
    {
        public AccountingOfficeApiFactory Factory { get; } = factory;
        public HttpClient Admin { get; } = admin;
        public HttpClient Colleague { get; } = colleague;
        public Guid AdminId { get; } = adminId;
        public Guid MemberId { get; } = memberId;
        public Guid ClientId { get; } = clientId;
        public Guid ContactId { get; } = contactId;
        public Guid RequestId { get; } = requestId;

        public static async Task<OfficeScenario> CreateAsync(bool withOtherClient = true, bool completedFiscal = false,
            string? documentStorageRoot = null, string? databaseConnection = null)
        {
            var factory = new AccountingOfficeApiFactory(documentStorageRoot, databaseConnection);
            HttpClient? admin = null;
            HttpClient? colleague = null;
            try
            {
                if (databaseConnection is not null)
                {
                    await using var guard = factory.Services.CreateAsyncScope();
                    var actual = guard.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>().Database.GetConnectionString();
                    if (actual != databaseConnection) throw new InvalidOperationException("A conexão do fixture não corresponde ao banco descartável solicitado.");
                }
                await ResetDatabaseAsync(factory.Services);
                admin = Browser(factory);
                colleague = Browser(factory);
                Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/v1/setup", new
                {
                    LegalName = "Escritório fictício", TaxId = "00.000.000/0001-00", OfficeEmail = "office@example.com",
                    AdminEmail = "admin@example.com", AdminName = "Admin", AdminPassword = "Admin#2026",
                })).StatusCode);
                Assert.Equal(HttpStatusCode.NoContent, (await Login(admin, "admin@example.com", "Admin#2026")).StatusCode);
                Guid adminId;
                Guid memberId;
                await using (var scope = factory.Services.CreateAsyncScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
                    var actor = await db.TeamMembers.SingleAsync(member => member.Email == "admin@example.com");
                    adminId = actor.Id;
                    var member = new TeamMember(actor.OfficeId, "colega@example.com", "Colega fictício", TeamRole.Analyst, DateTimeOffset.UtcNow);
                    memberId = member.Id;
                    db.TeamMembers.Add(member);
                    var office = new Office("Outro escritório", null, "11.111.111/0001-11", "other@example.com", DateTimeOffset.UtcNow);
                    var foreign = new TeamMember(office.Id, "foreign@example.com", "Outro admin", TeamRole.Admin, DateTimeOffset.UtcNow);
                    db.Offices.Add(office);
                    db.TeamMembers.Add(foreign);
                    db.Clients.Add(Client.Register(foreign, foreign, new ClientRegistrationData(EntityType.Company,
                        "55.555.555/0001-55", "Cliente externo da fixture", null, ServiceScope.Mixed, null, null,
                        new DateOnly(2026, 11, 1)), new DateOnly(2026, 11, 1), DateTimeOffset.UtcNow));
                    db.Entry(foreign).Property(row => row.IsActive).CurrentValue = false;
                    await db.SaveChangesAsync();
                    var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                    var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = member.Email, Email = member.Email,
                        EmailConfirmed = true, FullName = member.FullName, OfficeId = member.OfficeId,
                        TeamMemberId = member.Id, Role = member.Role, UserKind = ApplicationUserKind.OfficeMember };
                    Assert.True((await users.CreateAsync(user, "Colleague#2026")).Succeeded);
                }
                Assert.Equal(HttpStatusCode.NoContent, (await Login(colleague, "colega@example.com", "Colleague#2026")).StatusCode);
                async Task<Guid> Register(string taxId, string name)
                {
                    var response = await admin.PostAsJsonAsync("/api/v1/clients", new
                    {
                        EntityType = "Company", TaxId = taxId, LegalName = name, TradeName = name,
                        ServiceScope = "Mixed", StartOfService = "2026-11-01",
                    });
                    Assert.Equal(HttpStatusCode.Created, response.StatusCode);
                    using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                    return json.RootElement.GetProperty("id").GetGuid();
                }
                var clientId = await Register("12.345.678/0001-95", "Cliente fictício");
                if (withOtherClient) await Register("98.765.432/0002-99", "Outra empresa fiscal");
                Guid contactId;
                Guid requestId;
                await using (var scope = factory.Services.CreateAsyncScope())
                {
                    var services = scope.ServiceProvider;
                    await services.GetRequiredService<IOfficeTeamAdministration>().AssignAsync(adminId, memberId, clientId, default);
                    var client = await services.GetRequiredService<AddClientContactHandler>().HandleAsync(new(adminId, clientId,
                        "Contato fictício", "contact@example.com", null, ClientContactRole.Finance), default);
                    contactId = client.Contacts.Single().Id;
                    var request = await services.GetRequiredService<OpenServiceRequestHandler>().HandleAsync(new(clientId, contactId,
                        ServiceRequestType.Payroll, ServiceRequestPriority.Normal, "Teste de menção", "Conferir documentos fictícios."), default);
                    requestId = request.Id;
                    if (completedFiscal)
                    {
                        var routines = services.GetRequiredService<IFiscalRoutineService>();
                        var month = new DateOnly(2026, 11, 1);
                        await routines.StartAsync(adminId, clientId, month, default);
                        await routines.PlanAsync(adminId, clientId, month, memberId, new DateOnly(2000, 1, 1), default);
                        await routines.CompleteAsync(adminId, clientId, month, FiscalRoutineStep.ReviewDocuments, default);
                        await routines.CompleteAsync(memberId, clientId, month, FiscalRoutineStep.ResolvePendingItems, default);
                        await routines.CompleteAsync(adminId, clientId, month, FiscalRoutineStep.ReleaseForExternalProcessing, default);
                        await routines.StartAsync(adminId, clientId, month.AddMonths(1), default);
                    }
                }
                Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/v1/clients/{clientId}/requests/{requestId}/comments",
                    new { Message = "Confira os documentos.", MentionedTeamMemberId = memberId })).StatusCode);
                return new OfficeScenario(factory, admin, colleague, adminId, memberId, clientId, contactId, requestId);
            }
            catch
            {
                admin?.Dispose(); colleague?.Dispose(); await factory.DisposeAsync(); throw;
            }
        }

        public async ValueTask DisposeAsync()
        {
            Admin.Dispose(); Colleague.Dispose(); await Factory.DisposeAsync();
        }
    }
}

