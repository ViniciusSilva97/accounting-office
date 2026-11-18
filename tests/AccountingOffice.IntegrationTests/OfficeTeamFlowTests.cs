using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.RegularExpressions;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Domain.ServiceRequests;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Offices;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    private const string DefaultConnection =
        "Host=localhost;Port=5432;Database=accounting_test;Username=accounting;Password=accounting";

    [Fact]
    public async Task Administrator_creates_activates_assigns_and_mentions_a_colleague()
    {
        await using var factory = new AccountingOfficeApiFactory();
        await ResetDatabaseAsync(factory.Services);
        using var admin = Browser(factory);
        using var colleague = Browser(factory);
        Assert.Equal(HttpStatusCode.Redirect, (await colleague.GetAsync("/team")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await colleague.GetAsync("/team/service-status")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/v1/setup", new
        {
            LegalName = "Escritório fictício", TradeName = "Teste",
            TaxId = "00.000.000/0001-00", OfficeEmail = "office@example.com",
            AdminEmail = "admin@example.com", AdminName = "Admin", AdminPassword = "Admin#2026",
        })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Login(admin, "admin@example.com", "Admin#2026")).StatusCode);
        var page = await admin.GetAsync("/team");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("no-store", page.Headers.CacheControl?.ToString() ?? "");
        Assert.Contains("/team/service-status", await page.Content.ReadAsStringAsync());
        var serviceStatus = await admin.GetAsync("/team/service-status");
        Assert.Equal(HttpStatusCode.OK, serviceStatus.StatusCode);
        Assert.Contains("no-store", serviceStatus.Headers.CacheControl?.ToString() ?? "");
        var statusHtml = WebUtility.HtmlDecode(await serviceStatus.Content.ReadAsStringAsync());
        Assert.Contains("PostgreSQL)</th><td>Disponível</td>", statusHtml);
        Assert.Contains("Meilisearch)</th><td>Desativada</td>", statusHtml);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync("/team?handler=Create",
            new FormUrlEncodedContent(new Dictionary<string, string>
            { ["Input.FullName"] = "Sem token" }))).StatusCode);

        var create = await PostForm(admin, "Create", new()
        {
            ["Input.FullName"] = "Colega fictício", ["Input.Email"] = "COLEGA@example.com",
            ["Input.Role"] = "Analyst",
        });
        Assert.Equal(HttpStatusCode.OK, create.StatusCode);
        var firstLink = ActivationLink(await create.Content.ReadAsStringAsync());
        Assert.DoesNotContain("activation-link", await admin.GetStringAsync("/team"));
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await Login(colleague, "colega@example.com", "Admin#2026")).StatusCode);

        Guid memberId;
        Guid adminId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            memberId = (await db.TeamMembers.SingleAsync(m => m.Email == "colega@example.com")).Id;
            adminId = (await db.TeamMembers.SingleAsync(m => m.Email == "admin@example.com")).Id;
            var user = await db.Users.SingleAsync(u => u.TeamMemberId == memberId);
            Assert.Null(user.PasswordHash);
        }
        var duplicate = await PostForm(admin, "Create", new()
        {
            ["Input.FullName"] = "Duplicado", ["Input.Email"] = "colega@example.com",
            ["Input.Role"] = "Admin",
        });
        Assert.DoesNotContain("activation-link", await duplicate.Content.ReadAsStringAsync());
        var invalid = await PostForm(admin, "Create", new()
        {
            ["Input.FullName"] = "Inválido", ["Input.Email"] = "invalid@example.com",
            ["Input.Role"] = "999",
        });
        Assert.DoesNotContain("activation-link", await invalid.Content.ReadAsStringAsync());
        var oversized = await PostForm(admin, "Create", new()
        {
            ["Input.FullName"] = new string('A', 181), ["Input.Email"] = "long@example.com",
            ["Input.Role"] = "Analyst",
        });
        Assert.DoesNotContain("activation-link", await oversized.Content.ReadAsStringAsync());

        var reissue = await PostForm(admin, "Reissue", new() { ["memberId"] = memberId.ToString() });
        var link = ActivationLink(await reissue.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await SetPassword(colleague, firstLink)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await Login(colleague, "colega@example.com", "Colleague#2026")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await SetPassword(colleague, link)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SetPassword(colleague, link)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await Login(colleague, "colega@example.com", "Colleague#2026")).StatusCode);
        var deniedPage = await colleague.GetAsync("/team");
        Assert.Equal(HttpStatusCode.Redirect, deniedPage.StatusCode);
        Assert.StartsWith("/account/access-denied", deniedPage.Headers.Location?.PathAndQuery);
        var deniedStatus = await colleague.GetAsync("/team/service-status");
        Assert.Equal(HttpStatusCode.Redirect, deniedStatus.StatusCode);
        Assert.StartsWith("/account/access-denied", deniedStatus.Headers.Location?.PathAndQuery);
        var activatedReissue = await PostForm(admin, "Reissue", new() { ["memberId"] = memberId.ToString() });
        Assert.DoesNotContain("activation-link", await activatedReissue.Content.ReadAsStringAsync());

        var registration = await admin.PostAsJsonAsync("/api/v1/clients", new
        {
            EntityType = "Company", TaxId = "12.345.678/0001-95", LegalName = "Cliente fictício",
            TradeName = "Cliente", ServiceScope = "Mixed", StartOfService = "2026-11-01",
        });
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        var json = System.Text.Json.JsonDocument.Parse(await registration.Content.ReadAsStringAsync());
        var clientId = json.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Forbidden,
            (await colleague.GetAsync($"/api/v1/clients/{clientId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await colleague.GetAsync($"/clients/{clientId}/fiscal-routine?competencia=2026-11")).StatusCode);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var assigned = await PostForm(admin, "Assign", new()
            {
                ["memberId"] = memberId.ToString(), ["clientId"] = clientId.ToString(),
            });
            Assert.Equal(HttpStatusCode.Redirect, assigned.StatusCode);
        }
        Assert.Equal(HttpStatusCode.OK,
            (await colleague.GetAsync($"/api/v1/clients/{clientId}")).StatusCode);

        var contactResponse = await admin.PostAsJsonAsync($"/api/v1/clients/{clientId}/contacts",
            new { FullName = "Contato fictício", Email = "contact@example.com", Role = "Finance" });
        Assert.Equal(HttpStatusCode.Created, contactResponse.StatusCode);
        var contactJson = System.Text.Json.JsonDocument.Parse(await contactResponse.Content.ReadAsStringAsync());
        var contactId = contactJson.RootElement.GetProperty("contacts")[0].GetProperty("id").GetGuid();
        Guid requestId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var request = await scope.ServiceProvider.GetRequiredService<OpenServiceRequestHandler>()
                .HandleAsync(new OpenServiceRequestCommand(clientId, contactId,
                    ServiceRequestType.Payroll, ServiceRequestPriority.Normal,
                    "Teste de menção", "Conferir documentos fictícios."), default);
            requestId = request.Id;
        }
        Assert.Contains("Colega fict", await admin.GetStringAsync($"/clients/{clientId}/requests"));
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync(
            $"/api/v1/clients/{clientId}/requests/{requestId}/comments",
            new { Message = "Confira os documentos.", MentionedTeamMemberId = memberId })).StatusCode);
        var notifications = await colleague.GetStringAsync("/api/v1/notifications");
        Assert.Contains("ServiceRequestMentioned", notifications);
        Assert.Contains(requestId.ToString(), notifications);


        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            Assert.Equal(1, await db.ClientAssignments.CountAsync(a => a.ClientId == clientId && a.UserId == memberId));
            Assert.Equal(1, await db.AuditEvents.CountAsync(a => a.Action == "client.member_assigned"));
            Assert.Equal(1, await db.AuditEvents.CountAsync(a => a.Action == "team.member_created"));
            Assert.Equal(2, await db.TeamMembers.CountAsync());
            Assert.All(await db.AuditEvents.Where(a => a.Action.StartsWith("team.")).ToListAsync(),
                a => Assert.DoesNotContain("colega@example.com", a.MetadataJson));
            var service = scope.ServiceProvider.GetRequiredService<IOfficeTeamAdministration>();
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => service.ListAsync(memberId, default));
            await Assert.ThrowsAsync<DomainAuthorizationException>(() =>
                service.CreateAsync(memberId, "Intruso", "intruso@example.com", TeamRole.Admin, default));
            await Assert.ThrowsAsync<DomainValidationException>(() =>
                service.CreateAsync(adminId, "", "bad", (TeamRole)999, default));
            await Assert.ThrowsAsync<DomainAuthorizationException>(() =>
                service.AssignAsync(memberId, memberId, clientId, default));

            var office = new Office("Outro escritório", null, "11.111.111/0001-11", "other@example.com", DateTimeOffset.UtcNow);
            var other = new TeamMember(office.Id, "foreign@example.com", "Outro admin", TeamRole.Admin, DateTimeOffset.UtcNow);
            db.Offices.Add(office);
            db.TeamMembers.Add(other);
            await db.SaveChangesAsync();
            Assert.Empty((await service.ListAsync(other.Id, default)).Clients);
            await Assert.ThrowsAsync<DomainNotFoundException>(() => service.AssignAsync(other.Id, memberId, clientId, default));
            await Assert.ThrowsAsync<DomainNotFoundException>(() => service.AssignAsync(other.Id, other.Id, clientId, default));
            await Assert.ThrowsAsync<DomainNotFoundException>(() => service.ReissueAsync(other.Id, memberId, default));
            db.Entry(other).Property(m => m.IsActive).CurrentValue = false;
            await db.SaveChangesAsync();
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => service.ListAsync(other.Id, default));
        }

    }


    private static async Task VerifyLifecycle(AccountingOfficeApiFactory factory, HttpClient admin,
        HttpClient colleague, Guid adminId, Guid memberId, Guid clientId, Guid requestId)
    {
        var pending = await PostForm(admin, "Create", new()
        {
            ["Input.FullName"] = "Admin pendente", ["Input.Email"] = "pending@example.com",
            ["Input.Role"] = "Admin",
        });
        Assert.Equal(HttpStatusCode.OK, pending.StatusCode);
        // Um convite não ativado não pode ser a única conta administrativa restante.
        var lastAdmin = await PostForm(admin, "Access", new()
        {
            ["memberId"] = adminId.ToString(), ["role"] = "Analyst", ["isActive"] = "true",
        });
        Assert.Equal(HttpStatusCode.OK, lastAdmin.StatusCode);
        Assert.Contains("administrador ativo", await lastAdmin.Content.ReadAsStringAsync());
        var lastAdminDisabled = await PostForm(admin, "Access", new()
        {
            ["memberId"] = adminId.ToString(), ["role"] = "Admin", ["isActive"] = "false",
        });
        Assert.Equal(HttpStatusCode.OK, lastAdminDisabled.StatusCode);
        var malformed = await PostForm(admin, "Access", new() { ["memberId"] = memberId.ToString() });
        Assert.Equal(HttpStatusCode.OK, malformed.StatusCode);

        async Task Access(string role, bool active)
        {
            Assert.Equal(HttpStatusCode.Redirect, (await PostForm(admin, "Access", new()
            {
                ["memberId"] = memberId.ToString(), ["role"] = role,
                ["isActive"] = active.ToString(),
            })).StatusCode);
        }

        await Access("Viewer", true);
        Assert.Equal(HttpStatusCode.Unauthorized, (await colleague.GetAsync("/api/v1/clients")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Login(colleague, "colega@example.com", "Colleague#2026")).StatusCode);
        var fiscalPath = $"/clients/{clientId}/fiscal-routine";
        var fiscalPage = await colleague.GetStringAsync(fiscalPath + "?competencia=2026-11");
        Assert.Contains("3 de 3 etapas concluídas", fiscalPage);
        Assert.Contains("perdeu a permissão", WebUtility.HtmlDecode(fiscalPage));
        Assert.DoesNotContain("Salvar planejamento", fiscalPage);
        var evidencePath = fiscalPath + "/evidence";
        var evidencePage = await colleague.GetStringAsync(evidencePath + "?competencia=2041-02");
        Assert.DoesNotContain("Registrar como evidência", evidencePage);
        Assert.DoesNotContain("Retirar evidência", evidencePage);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostFiscalEvidence(colleague, evidencePath, "Record",
            ExtractAntiforgeryToken(evidencePage), "2041-02", Guid.NewGuid(), Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostFiscalEvidence(colleague, evidencePath, "Withdraw",
            ExtractAntiforgeryToken(evidencePage), "2041-02", Guid.NewGuid())).StatusCode);

        Assert.DoesNotContain("Salvar revisor", fiscalPage);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostFiscalReviewer(colleague, fiscalPath,
            ExtractAntiforgeryToken(fiscalPage), "2040-02", null)).StatusCode);
        Assert.DoesNotContain("/clients/fiscal-routines/generate",
            await colleague.GetStringAsync("/clients/fiscal-routines"));
        Assert.Equal(HttpStatusCode.Forbidden,
            (await colleague.GetAsync("/clients/fiscal-routines/generate")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostFiscalGeneration(colleague,
            ExtractAntiforgeryToken(fiscalPage), "2027-06", [clientId])).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await PostDelayJustification(colleague, fiscalPath,
            ExtractAntiforgeryToken(fiscalPage), "2028-01", Guid.NewGuid(), "Motivo fictício.")).StatusCode);
        var adminFiscalPage = await admin.GetStringAsync(fiscalPath + "?competencia=2026-11");
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(fiscalPath + "?handler=Plan",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(adminFiscalPage),
                ["competencia"] = "2026-11",
                ["assigneeId"] = memberId.ToString(),
            }))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostFiscalRoutine(colleague, fiscalPath,
            "Start", ExtractAntiforgeryToken(fiscalPage), "2027-01")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await colleague.PostAsJsonAsync(
            $"/api/v1/clients/{clientId}/requests/{requestId}/comments",
            new { Message = "Consulta não pode comentar." })).StatusCode);
        // Não administrador não pode alterar o próprio perfil nem remover acesso.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IOfficeTeamAdministration>();
            await Assert.ThrowsAsync<DomainAuthorizationException>(() =>
                service.UpdateAccessAsync(memberId, memberId, TeamRole.Admin, true, default));
            await Assert.ThrowsAsync<DomainAuthorizationException>(() =>
                service.RevokeAsync(memberId, memberId, clientId, default));
            await Assert.ThrowsAsync<DomainValidationException>(() =>
                service.UpdateAccessAsync(adminId, memberId, (TeamRole)999, true, default));
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var foreign = await db.TeamMembers.SingleAsync(m => m.Email == "foreign@example.com");
            await Assert.ThrowsAsync<DomainNotFoundException>(() =>
                service.UpdateAccessAsync(adminId, foreign.Id, TeamRole.Admin, true, default));
            await Assert.ThrowsAsync<DomainNotFoundException>(() =>
                service.RevokeAsync(adminId, foreign.Id, clientId, default));
        }
        for (var i = 0; i < 2; i++)
            Assert.Equal(HttpStatusCode.Redirect, (await PostForm(admin, "Revoke", new()
            {
                ["memberId"] = memberId.ToString(), ["clientId"] = clientId.ToString(),
            })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await colleague.GetAsync("/api/v1/clients")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Login(colleague, "colega@example.com", "Colleague#2026")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await colleague.GetAsync($"/api/v1/clients/{clientId}")).StatusCode);
        await VerifyRevokedOfficeMessageReads(factory, colleague, clientId);
        Assert.Equal(HttpStatusCode.Forbidden, (await colleague.GetAsync(evidencePath + "?competencia=2041-02")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostFiscalEvidence(colleague, evidencePath, "Record",
            ExtractAntiforgeryToken(evidencePage), "2041-02", Guid.NewGuid(), Guid.NewGuid())).StatusCode);

        Assert.DoesNotContain("FiscalRoutine", await colleague.GetStringAsync("/api/v1/notifications"));
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsJsonAsync(
            $"/api/v1/clients/{clientId}/requests/{requestId}/comments",
            new { Message = "Não notificar sem acesso.", MentionedTeamMemberId = memberId })).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await PostForm(admin, "Assign", new()
        {
            ["memberId"] = memberId.ToString(), ["clientId"] = clientId.ToString(),
        })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await colleague.GetAsync($"/api/v1/clients/{clientId}")).StatusCode);

        await Access("Viewer", false);
        Assert.Equal(HttpStatusCode.Unauthorized, (await colleague.GetAsync("/api/v1/clients")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(colleague, "colega@example.com", "Colleague#2026")).StatusCode);
        // Redefinir senha de uma conta inativa não reativa o login.
        string resetLink;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await manager.FindByEmailAsync("colega@example.com");
            Assert.NotNull(user);
            var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(
                await manager.GeneratePasswordResetTokenAsync(user)));
            resetLink = QueryHelpers.AddQueryString("http://localhost/account/reset-password",
                new Dictionary<string, string?> { ["email"] = user.Email, ["code"] = code });
        }
        Assert.Equal(HttpStatusCode.Redirect, (await SetPassword(colleague, resetLink)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(colleague, "colega@example.com", "Colleague#2026")).StatusCode);
        await Access("Viewer", true);
        Assert.Equal(HttpStatusCode.NoContent, (await Login(colleague, "colega@example.com", "Colleague#2026")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await colleague.GetAsync($"/api/v1/clients/{clientId}")).StatusCode);
        await Access("Admin", true);
        Assert.Equal(HttpStatusCode.Unauthorized, (await colleague.GetAsync("/api/v1/clients")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Login(colleague, "colega@example.com", "Colleague#2026")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await colleague.GetAsync("/team")).StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var history = await db.ClientAssignments.Where(a => a.ClientId == clientId && a.UserId == memberId).ToListAsync();
            Assert.Equal(2, history.Count);
            Assert.Single(history, a => a.RevokedAt is null);
            Assert.Single(history, a => a.RevokedAt is not null);
            Assert.Equal(1, await db.AuditEvents.CountAsync(a => a.Action == "client.member_revoked"));
            Assert.Equal(4, await db.AuditEvents.CountAsync(a => a.Action == "team.access_changed"));
            var revoked = history.Single(a => a.RevokedAt is not null);
            db.ClientAssignments.Remove(revoked);
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }

        // Duas sessões concorrentes não podem rebaixar os dois últimos administradores ativados.
        async Task<bool> Demote(Guid id)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            try
            {
                await scope.ServiceProvider.GetRequiredService<IOfficeTeamAdministration>()
                    .UpdateAccessAsync(id, id, TeamRole.Analyst, true, default);
                return true;
            }
            catch (DomainConflictException) { return false; }
        }
        var results = await Task.WhenAll(Demote(adminId), Demote(memberId));
        Assert.Single(results, success => success);
        Assert.Single(results, success => !success);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            Assert.Equal(1, await db.TeamMembers.CountAsync(m =>
                (m.Id == adminId || m.Id == memberId) && m.IsActive && m.Role == TeamRole.Admin));
        }
    }

    private static HttpClient Browser(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

    private static Task<HttpResponseMessage> Login(HttpClient client, string email, string password) =>
        client.PostAsJsonAsync("/api/v1/auth/login", new { Email = email, Password = password, RememberMe = false });

    private static async Task<HttpResponseMessage> PostForm(HttpClient client, string handler,
        Dictionary<string, string> values)
    {
        values["__RequestVerificationToken"] = ExtractAntiforgeryToken(await client.GetStringAsync("/team"));
        return await client.PostAsync("/team?handler=" + handler, new FormUrlEncodedContent(values));
    }

    private static string ActivationLink(string html)
    {
        var match = Regex.Match(html, "id=\"activation-link\"[^>]*value=\"([^\"]+)\"");
        Assert.True(match.Success, html);
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private static async Task<HttpResponseMessage> SetPassword(HttpClient client, string link)
    {
        var uri = new Uri(link);
        var query = QueryHelpers.ParseQuery(uri.Query);
        var html = await client.GetStringAsync(uri.PathAndQuery);
        return await client.PostAsync("/account/reset-password", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractAntiforgeryToken(html),
            ["Input.Email"] = query["email"].ToString(),
            ["Input.Code"] = query["code"].ToString(),
            ["Input.Password"] = "Colleague#2026",
            ["Input.ConfirmPassword"] = "Colleague#2026",
        }));
    }

    private static string ExtractAntiforgeryToken(string html)
    {
        var match = Regex.Match(
            html,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
            RegexOptions.CultureInvariant);
        Assert.True(match.Success, "O formulário não contém token antiforgery.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private static async Task ResetDatabaseAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        await dbContext.Database.EnsureDeletedAsync();
        await dbContext.Database.MigrateAsync();
    }

    private sealed class AccountingOfficeApiFactory(string? documentStorageRoot = null, string? databaseConnection = null) : WebApplicationFactory<Program>
    {
        public PortfolioTestClock Clock { get; } = new();
        public AssistantReplyHandler Assistant { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            if (databaseConnection is not null)
                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<DbContextOptions<AccountingOfficeDbContext>>();
                    services.RemoveAll<IDbContextOptionsConfiguration<AccountingOfficeDbContext>>();
                    services.AddDbContext<AccountingOfficeDbContext>(options => options.UseNpgsql(databaseConnection));
                });
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IApplicationClock>(Clock);
                services.AddHttpClient("office-assistant").ConfigurePrimaryHttpMessageHandler(() => Assistant);
            });
            builder.ConfigureAppConfiguration(
                configuration => configuration.AddInMemoryCollection(
                    new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:AccountingOffice"] =
                            Environment.GetEnvironmentVariable("TEST_DATABASE_CONNECTION")
                            ?? DefaultConnection,
                        ["Database:ApplyMigrations"] = "false",
                        ["Search:Enabled"] = "false",
                        // These scenarios seed queue states; the processor has its own flow tests.
                        ["BusinessFileProcessing:Enabled"] = "false",
                        ["Assistant:OllamaUrl"] = "http://ollama:11434",
                        ["Realtime:PublicOrigin"] = "",
                    }));
            if (documentStorageRoot is not null)
                builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                    new Dictionary<string, string?> { ["DocumentStorage:RootPath"] = documentStorageRoot }));
        }
    }

    private sealed class PortfolioTestClock : IApplicationClock
    {
        public DateTimeOffset? FixedNow { get; set; }
        public DateTimeOffset UtcNow => FixedNow ?? DateTimeOffset.UtcNow;

        public DateOnly Today(string timezone) =>
            DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(UtcNow, TimeZoneInfo.FindSystemTimeZoneById(timezone)).DateTime);
    }
}



