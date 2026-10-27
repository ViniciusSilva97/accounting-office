using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using AccountingOffice.Application.Clients;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class AuthenticationFlowTests
{
    private const string DefaultConnection =
        "Host=localhost;Port=5432;Database=accounting_test;Username=accounting;Password=accounting";

    [Fact]
    public async Task Authenticated_flow_matches_the_v01_acceptance_scenario()
    {
        await using var factory = new AccountingOfficeApiFactory();
        await ResetDatabaseAsync(factory.Services);
        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                HandleCookies = true,
            });

        var anonymous = await client.GetAsync("/api/v1/clients");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        var protectedPage = await client.GetAsync("/clients");
        Assert.Equal(HttpStatusCode.Redirect, protectedPage.StatusCode);
        Assert.NotNull(protectedPage.Headers.Location);
        Assert.StartsWith(
            "/account/login",
            protectedPage.Headers.Location.PathAndQuery,
            StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/account/login")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/setup")).StatusCode);

        var setup = await client.PostAsJsonAsync(
            "/api/v1/setup",
            new
            {
                LegalName = "Escritório Exemplo Ltda",
                TradeName = "Escritório Exemplo",
                TaxId = "00.000.000/0001-00",
                OfficeEmail = "contato@example.com",
                AdminEmail = "admin@example.com",
                AdminName = "Administrador",
                AdminPassword = "Admin#2026",
            });
        Assert.Equal(HttpStatusCode.Created, setup.StatusCode);

        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new
            {
                Email = "admin@example.com",
                Password = "Admin#2026",
                RememberMe = false,
            });
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        var createPage = await client.GetAsync("/clients/new");
        Assert.Equal(HttpStatusCode.OK, createPage.StatusCode);
        var createToken = ExtractAntiforgeryToken(await createPage.Content.ReadAsStringAsync());
        var formRegistration = await client.PostAsync(
            "/clients/new",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = createToken,
                    ["Input.EntityType"] = "0",
                    ["Input.TaxId"] = "98.765.432/0001-99",
                    ["Input.LegalName"] = "Cliente Web Ltda",
                    ["Input.TradeName"] = "Cliente Web",
                    ["Input.ServiceScope"] = "0",
                    ["Input.StartOfService"] = "2026-10-14",
                    ["Input.Email"] = "web@example.com",
                    ["Input.Phone"] = "31988888888",
                }));
        Assert.Equal(HttpStatusCode.Redirect, formRegistration.StatusCode);
        Assert.NotNull(formRegistration.Headers.Location);
        Assert.StartsWith(
            "/clients/",
            formRegistration.Headers.Location.OriginalString,
            StringComparison.Ordinal);

        var registration = await client.PostAsJsonAsync(
            "/api/v1/clients",
            new
            {
                ResponsibleId = (Guid?)null,
                EntityType = "Company",
                TaxId = "12.345.678/0001-95",
                LegalName = "Cliente Exemplo Ltda",
                TradeName = "Cliente Exemplo",
                ServiceScope = "Mixed",
                Email = "cliente@example.com",
                Phone = "31999999999",
                StartOfService = "2026-10-14",
            });
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        var registered = await registration.Content.ReadFromJsonAsync<ClientSnapshot>(JsonOptions);
        Assert.NotNull(registered);
        Assert.Equal(6, registered.OnboardingTasks.Count);
        Assert.Equal(ClientStatus.Onboarding, registered.Status);
        Assert.Empty(registered.Contacts);

        var contactCreation = await client.PostAsJsonAsync(
            $"/api/v1/clients/{registered.Id}/contacts",
            new
            {
                FullName = "Maria Financeiro",
                Email = "MARIA.FINANCEIRO@example.com",
                Phone = "31977777777",
                Role = "Finance",
            });
        var contactCreationPayload = await contactCreation.Content.ReadAsStringAsync();
        Assert.True(
            contactCreation.StatusCode == HttpStatusCode.Created,
            $"Criação do contato retornou {contactCreation.StatusCode}: {contactCreationPayload}");
        var withContact = await contactCreation.Content.ReadFromJsonAsync<ClientSnapshot>(
            JsonOptions);
        Assert.NotNull(withContact);
        var contact = Assert.Single(withContact.Contacts);
        Assert.Equal("maria.financeiro@example.com", contact.Email);
        Assert.Equal(ClientContactRole.Finance, contact.Role);

        var duplicateContact = await client.PostAsJsonAsync(
            $"/api/v1/clients/{registered.Id}/contacts",
            new
            {
                FullName = "Contato duplicado",
                Email = "maria.financeiro@example.com",
                Phone = (string?)null,
                Role = "Operational",
            });
        Assert.Equal(HttpStatusCode.Conflict, duplicateContact.StatusCode);

        var list = await client.GetAsync("/api/v1/clients");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var payload = await list.Content.ReadAsStringAsync();
        Assert.Contains("Cliente Exemplo Ltda", payload);
        var clientsPage = await client.GetStringAsync("/clients");
        Assert.Contains("Cliente Exemplo Ltda", clientsPage);

        var detailsPage = await client.GetAsync($"/clients/{registered.Id}");
        Assert.Equal(HttpStatusCode.OK, detailsPage.StatusCode);
        var detailsHtml = await detailsPage.Content.ReadAsStringAsync();
        Assert.Contains("Maria Financeiro", detailsHtml);
        Assert.Contains("maria.financeiro@example.com", detailsHtml);
        var completionToken = ExtractAntiforgeryToken(detailsHtml);
        var firstTask = registered.OnboardingTasks.First();
        var formCompletion = await client.PostAsync(
            $"/clients/{registered.Id}?handler=Complete",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = completionToken,
                    ["id"] = registered.Id.ToString(),
                    ["taskId"] = firstTask.Id.ToString(),
                }));
        Assert.Equal(HttpStatusCode.Redirect, formCompletion.StatusCode);

        foreach (var task in registered.OnboardingTasks)
        {
            var completion = await client.PostAsync(
                $"/api/v1/clients/{registered.Id}/onboarding/{task.Id}/complete",
                content: null);
            Assert.Equal(HttpStatusCode.OK, completion.StatusCode);
        }

        var details = await client.GetFromJsonAsync<ClientSnapshot>(
            $"/api/v1/clients/{registered.Id}",
            JsonOptions);
        Assert.NotNull(details);
        Assert.Equal(ClientStatus.Active, details.Status);
        Assert.All(
            details.OnboardingTasks,
            task => Assert.Equal(OnboardingTaskStatus.Done, task.Status));

        var audit = await client.GetFromJsonAsync<List<AuditSnapshot>>(
            $"/api/v1/clients/{registered.Id}/audit",
            JsonOptions);
        Assert.NotNull(audit);
        Assert.Single(audit, item => item.Action == "client.registered");
        Assert.Single(audit, item => item.Action == "client.contact_added");
        Assert.Equal(6, audit.Count(item => item.Action == "onboarding.task_completed"));
        Assert.Single(audit, item => item.Action == "client.activated");

        var logout = await client.PostAsync("/api/v1/auth/logout", content: null);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await client.GetAsync("/api/v1/clients")).StatusCode);
    }

    private static JsonSerializerOptions JsonOptions
    {
        get
        {
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            options.Converters.Add(new JsonStringEnumConverter());
            return options;
        }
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

    private sealed class AccountingOfficeApiFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration(
                configuration => configuration.AddInMemoryCollection(
                    new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:AccountingOffice"] =
                            Environment.GetEnvironmentVariable("TEST_DATABASE_CONNECTION")
                            ?? DefaultConnection,
                        ["Database:ApplyMigrations"] = "false",
                    }));
        }
    }
}

