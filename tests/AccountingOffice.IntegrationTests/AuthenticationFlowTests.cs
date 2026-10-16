using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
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
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/clients/new")).StatusCode);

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

        var list = await client.GetAsync("/api/v1/clients");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var payload = await list.Content.ReadAsStringAsync();
        Assert.Contains("Cliente Exemplo Ltda", payload);
        var clientsPage = await client.GetStringAsync("/clients");
        Assert.Contains("Cliente Exemplo Ltda", clientsPage);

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
