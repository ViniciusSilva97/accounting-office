using System.Net;
using System.Net.Http.Json;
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
    public async Task Protected_api_requires_login_and_uses_identity_cookie()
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

        var list = await client.GetAsync("/api/v1/clients");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var payload = await list.Content.ReadAsStringAsync();
        Assert.Contains("Cliente Exemplo Ltda", payload);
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
