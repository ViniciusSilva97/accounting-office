using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using AccountingOffice.Api.Security;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class PasswordRecoveryFlowTests
{
    private const string DefaultConnection =
        "Host=localhost;Port=5432;Database=accounting_test;Username=accounting;Password=accounting";

    [Fact]
    public async Task Password_reset_is_generic_single_use_audited_and_revokes_old_session()
    {
        var capture = new CapturingPasswordResetEmailSender();
        await using var factory = new AccountingOfficeApiFactory(capture);
        await ResetDatabaseAsync(factory.Services);
        using var recoveryClient = CreateClient(factory);
        using var oldSessionClient = CreateClient(factory);

        var setup = await recoveryClient.PostAsJsonAsync(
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

        var oldLogin = await oldSessionClient.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { Email = "admin@example.com", Password = "Admin#2026", RememberMe = false });
        Assert.Equal(HttpStatusCode.NoContent, oldLogin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await oldSessionClient.GetAsync("/clients")).StatusCode);

        var unknownResponse = await RequestResetAsync(recoveryClient, "unknown@example.com");
        Assert.Equal(HttpStatusCode.Redirect, unknownResponse.StatusCode);
        Assert.Equal("/account/forgot-password/confirmation", unknownResponse.Headers.Location?.OriginalString);
        Assert.Null(capture.ResetUrl);

        var knownResponse = await RequestResetAsync(recoveryClient, "admin@example.com");
        Assert.Equal(HttpStatusCode.Redirect, knownResponse.StatusCode);
        Assert.Equal("/account/forgot-password/confirmation", knownResponse.Headers.Location?.OriginalString);
        var resetUrl = Assert.IsType<string>(capture.ResetUrl);

        var resetUri = new Uri(resetUrl);
        var query = QueryHelpers.ParseQuery(resetUri.Query);
        var resetPage = await recoveryClient.GetAsync(resetUri.PathAndQuery);
        Assert.Equal(HttpStatusCode.OK, resetPage.StatusCode);
        Assert.Contains("no-store", resetPage.Headers.CacheControl?.ToString() ?? string.Empty);
        var resetHtml = await resetPage.Content.ReadAsStringAsync();
        var reset = await recoveryClient.PostAsync(
            "/account/reset-password",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(resetHtml),
                    ["Input.Email"] = query["email"].ToString(),
                    ["Input.Code"] = query["code"].ToString(),
                    ["Input.Password"] = "NewAdmin#2026",
                    ["Input.ConfirmPassword"] = "NewAdmin#2026",
                }));
        Assert.Equal(HttpStatusCode.Redirect, reset.StatusCode);
        Assert.Equal("/account/reset-password/confirmation", reset.Headers.Location?.OriginalString);

        var reusedPage = await recoveryClient.GetAsync(resetUri.PathAndQuery);
        var reusedHtml = await reusedPage.Content.ReadAsStringAsync();
        var reused = await recoveryClient.PostAsync(
            "/account/reset-password",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(reusedHtml),
                    ["Input.Email"] = query["email"].ToString(),
                    ["Input.Code"] = query["code"].ToString(),
                    ["Input.Password"] = "Another#2026",
                    ["Input.ConfirmPassword"] = "Another#2026",
                }));
        Assert.Equal(HttpStatusCode.OK, reused.StatusCode);

        var oldPasswordLogin = await recoveryClient.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { Email = "admin@example.com", Password = "Admin#2026", RememberMe = false });
        Assert.Equal(HttpStatusCode.Unauthorized, oldPasswordLogin.StatusCode);
        var newPasswordLogin = await recoveryClient.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { Email = "admin@example.com", Password = "NewAdmin#2026", RememberMe = false });
        Assert.Equal(HttpStatusCode.NoContent, newPasswordLogin.StatusCode);
        await recoveryClient.PostAsync("/api/v1/auth/logout", content: null);
        var reusedPasswordLogin = await recoveryClient.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { Email = "admin@example.com", Password = "Another#2026", RememberMe = false });
        Assert.Equal(HttpStatusCode.Unauthorized, reusedPasswordLogin.StatusCode);

        var oldSession = await oldSessionClient.GetAsync("/clients");
        Assert.Equal(HttpStatusCode.Redirect, oldSession.StatusCode);
        Assert.StartsWith(
            "/account/login",
            oldSession.Headers.Location?.PathAndQuery,
            StringComparison.Ordinal);

        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        Assert.Equal(
            2,
            await dbContext.SecurityAuditEvents.CountAsync(item =>
                item.UserId != Guid.Empty
                && (item.Action == "identity.password_reset_requested"
                    || item.Action == "identity.password_reset_completed")));
    }

    private static HttpClient CreateClient(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                HandleCookies = true,
            });

    private static async Task<HttpResponseMessage> RequestResetAsync(
        HttpClient client,
        string email)
    {
        var page = await client.GetAsync("/account/forgot-password");
        var html = await page.Content.ReadAsStringAsync();
        return await client.PostAsync(
            "/account/forgot-password",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(html),
                    ["Input.Email"] = email,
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

    private sealed class CapturingPasswordResetEmailSender : IPasswordResetEmailSender
    {
        public string? ResetUrl { get; private set; }

        public Task SendAsync(
            ApplicationUser user,
            string resetUrl,
            CancellationToken cancellationToken)
        {
            ResetUrl = resetUrl;
            return Task.CompletedTask;
        }
    }

    private sealed class AccountingOfficeApiFactory(
        CapturingPasswordResetEmailSender capture) : WebApplicationFactory<Program>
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
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IPasswordResetEmailSender>();
                services.AddSingleton<IPasswordResetEmailSender>(capture);
            });
        }
    }
}

