using System.Net;
using System.Net.Http.Json;
using AccountingOffice.Domain.Audit;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class PortalAuthenticationFlowTests
{
    [Fact]
    public async Task Office_member_can_enable_mfa_and_manage_single_use_recovery_codes()
    {
        await using var factory = new AccountingOfficeApiFactory();
        await TestDatabase.ResetAsync(factory.Services);
        HttpClient Browser() => factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true,
        });
        using var office = Browser();
        using var oldSession = Browser();
        using var login = Browser();
        const string path = "/account/security";
        Assert.Equal(HttpStatusCode.Redirect, (await office.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await office.PostAsJsonAsync("/api/v1/setup", new
        {
            LegalName = "Escritório MFA", TradeName = "Escritório MFA",
            TaxId = "00.000.000/0001-00", OfficeEmail = "office-mfa@example.com",
            AdminEmail = "admin-mfa@example.com", AdminName = "Administrador MFA",
            AdminPassword = "Admin#2026",
        })).StatusCode);

        Task<HttpResponseMessage> PasswordLogin(HttpClient browser) =>
            browser.PostAsJsonAsync("/api/v1/auth/login", new
            {
                Email = "admin-mfa@example.com", Password = "Admin#2026", RememberMe = false,
            });
        Assert.Equal(HttpStatusCode.NoContent, (await PasswordLogin(office)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PasswordLogin(oldSession)).StatusCode);
        var initial = await office.GetAsync(path);
        Assert.Contains("no-store", initial.Headers.CacheControl?.ToString() ?? "");
        var initialHtml = await initial.Content.ReadAsStringAsync();
        Assert.DoesNotContain("shared-key", initialHtml);
        Assert.Equal(HttpStatusCode.BadRequest, (await office.PostAsync(path,
            new FormUrlEncodedContent(new Dictionary<string, string> { ["operation"] = "prepare" }))).StatusCode);

        async Task<HttpResponseMessage> Change(string operation, string password, string code = "")
        {
            var page = await office.GetStringAsync(path);
            return await office.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(page),
                ["operation"] = operation, ["Input.Password"] = password, ["Input.Code"] = code,
            }));
        }
        var rejected = await Change("prepare", "senha-incorreta");
        Assert.DoesNotContain("shared-key", await rejected.Content.ReadAsStringAsync());
        var prepared = await Change("prepare", "Admin#2026");
        var preparedHtml = await prepared.Content.ReadAsStringAsync();
        Assert.Contains("data:image/png;base64,", preparedHtml);
        var sharedKey = ExtractSharedKey(preparedHtml);
        var badCode = await Change("enable", "Admin#2026", "invalid");
        Assert.Contains("inválido", WebUtility.HtmlDecode(await badCode.Content.ReadAsStringAsync()));
        var enabled = await Change("enable", "Admin#2026", GenerateTotp(sharedKey));
        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);
        var enabledHtml = await enabled.Content.ReadAsStringAsync();
        var originalCodes = ExtractRecoveryCodes(enabledHtml);
        Assert.Equal(8, originalCodes.Count);
        Assert.DoesNotContain("shared-key", enabledHtml);
        Assert.Empty(ExtractRecoveryCodes(await office.GetStringAsync(path)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await oldSession.GetAsync("/api/v1/clients")).StatusCode);

        Assert.Equal(HttpStatusCode.Accepted, (await PasswordLogin(login)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await login.GetAsync("/api/v1/clients")).StatusCode);
        var mfaPage = await login.GetStringAsync("/account/login-mfa");
        var authenticated = await login.PostAsync("/account/login-mfa",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(mfaPage),
                ["Input.Code"] = GenerateTotp(sharedKey),
            }));
        Assert.Equal("/clients", authenticated.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await login.GetAsync("/api/v1/clients")).StatusCode);

        var rejectedRegeneration = await Change("regenerate", "senha-incorreta", GenerateTotp(sharedKey));
        Assert.Empty(ExtractRecoveryCodes(await rejectedRegeneration.Content.ReadAsStringAsync()));
        var regenerated = await Change("regenerate", "Admin#2026", GenerateTotp(sharedKey));
        var newCodes = ExtractRecoveryCodes(await regenerated.Content.ReadAsStringAsync());
        Assert.Equal(8, newCodes.Count);
        Assert.Equal(HttpStatusCode.Unauthorized, (await login.GetAsync("/api/v1/clients")).StatusCode);

        using var recovery = Browser();
        Assert.Equal(HttpStatusCode.Accepted, (await PasswordLogin(recovery)).StatusCode);
        async Task<HttpResponseMessage> Recover(string code)
        {
            var page = await recovery.GetStringAsync("/account/login-recovery");
            return await recovery.PostAsync("/account/login-recovery",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(page), ["Input.Code"] = code,
                }));
        }
        Assert.Equal(HttpStatusCode.OK, (await Recover(originalCodes[0])).StatusCode);
        var recovered = await Recover(newCodes[0]);
        Assert.Equal("/clients", recovered.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.NoContent, (await recovery.PostAsync("/api/v1/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await PasswordLogin(recovery)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Recover(newCodes[0])).StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var user = await db.Users.SingleAsync(user => user.Email == "admin-mfa@example.com");
        Assert.Equal(ApplicationUserKind.OfficeMember, user.UserKind);
        Assert.True(user.TwoFactorEnabled);
        var audit = await db.Set<SecurityAuditEvent>().Where(row => row.UserId == user.Id).ToListAsync();
        Assert.Single(audit, row => row.Action == "office.mfa_enabled");
        Assert.Single(audit, row => row.Action == "office.mfa_recovery_codes_regenerated");
        Assert.All(audit, row => Assert.DoesNotContain(sharedKey, row.MetadataJson));
    }
}
