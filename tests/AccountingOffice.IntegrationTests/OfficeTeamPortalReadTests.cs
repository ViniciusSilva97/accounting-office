using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using AccountingOffice.Api.Realtime;
using AccountingOffice.Application.Support;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Support;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    private static async Task VerifyPortalReadState(AccountingOfficeApiFactory factory, HttpClient admin,
        Guid adminId, Guid clientId, Guid conversationId)
    {
        var contactResponse = await admin.PostAsJsonAsync($"/api/v1/clients/{clientId}/contacts",
            new { FullName = "Segundo contato", Email = "second@example.com", Role = "Finance" });
        Assert.Equal(HttpStatusCode.Created, contactResponse.StatusCode);
        var contactJson = JsonDocument.Parse(await contactResponse.Content.ReadAsStringAsync());
        var secondContactId = contactJson.RootElement.GetProperty("contacts").EnumerateArray()
            .Single(c => c.GetProperty("email").GetString() == "second@example.com").GetProperty("id").GetGuid();
        ClaimsPrincipal firstPrincipal;
        ClaimsPrincipal secondPrincipal;
        Guid firstUserId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var principals = scope.ServiceProvider.GetRequiredService<IUserClaimsPrincipalFactory<ApplicationUser>>();
            var first = (await users.FindByEmailAsync("live@example.com"))!;
            firstUserId = first.Id;
            firstPrincipal = await principals.CreateAsync(first);
            var second = new ApplicationUser { Id = Guid.NewGuid(), UserName = "second@example.com", Email = "second@example.com",
                EmailConfirmed = true, FullName = "Segundo contato", OfficeId = first.OfficeId, ClientId = clientId,
                ClientContactId = secondContactId, UserKind = ApplicationUserKind.ClientContact, PortalAccessEnabled = true };
            Assert.True((await users.CreateAsync(second)).Succeeded);
            secondPrincipal = await principals.CreateAsync(second);
            var service = scope.ServiceProvider.GetRequiredService<PortalMessageReadService>();
            Assert.NotEmpty(await service.GetUnreadAsync(firstPrincipal, default));
            await Assert.ThrowsAsync<DomainValidationException>(() => service.MarkReadAsync(firstPrincipal, conversationId, [], default));
            await Assert.ThrowsAsync<DomainValidationException>(() => service.MarkReadAsync(firstPrincipal, conversationId, new Guid[201], default));
            var internalPrincipal = await principals.CreateAsync((await users.FindByEmailAsync("admin@example.com"))!);
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => service.GetUnreadAsync(internalPrincipal, default));
        }
        // Mint the same protected cookie as Identity; login/MFA are covered by their own flow suite.
        using var firstBrowser = PortalBrowser(factory, firstPrincipal);
        using var secondBrowser = PortalBrowser(factory, secondPrincipal);
        var firstPage = await firstBrowser.GetStringAsync("/portal/support");
        Assert.Contains("Marcar mensagens como lidas", firstPage);
        Assert.Contains("live-message-count", firstPage);
        var displayed = Regex.Matches(firstPage, "name=\"entryIds\"[^>]*value=\"([^\"]+)\"")
            .Select(match => Guid.Parse(match.Groups[1].Value)).ToArray();
        Assert.NotEmpty(displayed);
        var before = (await firstBrowser.GetFromJsonAsync<LiveState>("/api/live/state"))!;
        Assert.Equal(displayed.Length, before.UnreadMessages);
        Assert.Equal(HttpStatusCode.BadRequest, (await firstBrowser.PostAsync("/portal/support?handler=ReadMessages",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["conversationId"] = conversationId.ToString() }))).StatusCode);
        Guid freshEntryId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var next = await scope.ServiceProvider.GetRequiredService<AddOfficeSupportMessageHandler>()
                .HandleAsync(new(adminId, clientId, conversationId, "Chegou depois da tela"), default);
            freshEntryId = next.Entries.Single(e => e.Message == "Chegou depois da tela").Id;
        }
        var token = ExtractAntiforgeryToken(firstPage);
        async Task<HttpResponseMessage> Mark(Guid[] ids, Guid? conversation = null)
        {
            var values = new List<KeyValuePair<string, string>> {
                new("__RequestVerificationToken", token), new("conversationId", (conversation ?? conversationId).ToString()) };
            values.AddRange(ids.Select(id => new KeyValuePair<string, string>("entryIds", id.ToString())));
            return await firstBrowser.PostAsync("/portal/support?handler=ReadMessages", new FormUrlEncodedContent(values));
        }
        Assert.Equal(HttpStatusCode.Redirect, (await Mark(displayed)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Mark(displayed)).StatusCode);
        var after = (await firstBrowser.GetFromJsonAsync<LiveState>("/api/live/state"))!;
        Assert.Equal(1, after.UnreadMessages);
        Assert.NotEqual(before.Revision, after.Revision);
        var other = (await secondBrowser.GetFromJsonAsync<LiveState>("/api/live/state"))!;
        Assert.Equal(displayed.Length + 1, other.UnreadMessages);
        Assert.Equal(HttpStatusCode.Forbidden, (await Mark([freshEntryId], Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Mark([freshEntryId, Guid.NewGuid()])).StatusCode);
        Assert.Equal(1, (await firstBrowser.GetFromJsonAsync<LiveState>("/api/live/state"))!.UnreadMessages);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            Assert.Equal(displayed.Length, await db.Set<PortalMessageRead>().CountAsync(r => r.UserId == firstUserId));
            Assert.False(await db.Set<PortalMessageRead>().AnyAsync(r => r.EntryId == freshEntryId));
            var clientMessage = await db.SupportConversationEntries.FirstAsync(e => e.ConversationId == conversationId && e.ActorKind == SupportActorKind.ClientContact);
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => scope.ServiceProvider.GetRequiredService<PortalMessageReadService>()
                .MarkReadAsync(firstPrincipal, conversationId, [clientMessage.Id], default));
        }
        // A different real client in the same office cannot access or acknowledge the first client's entries.
        var registration = await admin.PostAsJsonAsync("/api/v1/clients", new {
            EntityType = "Company", TaxId = "98.765.432/0001-99", LegalName = "Outra empresa fictícia",
            TradeName = "Outra empresa", ServiceScope = "Mixed", StartOfService = "2026-11-01" });
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        var otherClientId = JsonDocument.Parse(await registration.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();
        var anotherContact = await admin.PostAsJsonAsync($"/api/v1/clients/{otherClientId}/contacts",
            new { FullName = "Contato de outra empresa", Email = "foreign-contact@example.com", Role = "Finance" });
        Assert.Equal(HttpStatusCode.Created, anotherContact.StatusCode);
        var otherContactId = JsonDocument.Parse(await anotherContact.Content.ReadAsStringAsync()).RootElement.GetProperty("contacts")[0].GetProperty("id").GetGuid();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var principals = scope.ServiceProvider.GetRequiredService<IUserClaimsPrincipalFactory<ApplicationUser>>();
            var first = (await users.FindByEmailAsync("live@example.com"))!;
            var third = new ApplicationUser { Id = Guid.NewGuid(), UserName = "foreign-contact@example.com", Email = "foreign-contact@example.com",
                EmailConfirmed = true, FullName = "Outro contato", OfficeId = first.OfficeId, ClientId = otherClientId,
                ClientContactId = otherContactId, UserKind = ApplicationUserKind.ClientContact, PortalAccessEnabled = true };
            Assert.True((await users.CreateAsync(third)).Succeeded);
            var thirdPrincipal = await principals.CreateAsync(third);
            var service = scope.ServiceProvider.GetRequiredService<PortalMessageReadService>();
            Assert.Empty(await service.GetUnreadAsync(thirdPrincipal, default));
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => service.MarkReadAsync(thirdPrincipal, conversationId, displayed, default));
            third.OfficeId = await scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>().Offices
                .Where(office => office.Id != first.OfficeId).Select(office => office.Id).FirstAsync();
            await users.UpdateAsync(third);
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => service.GetUnreadAsync(thirdPrincipal, default));
            // An already-issued cookie is rejected after revocation.
            await users.UpdateSecurityStampAsync(first);
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => service.MarkReadAsync(firstPrincipal, conversationId, [freshEntryId], default));
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await firstBrowser.GetAsync("/api/live/state")).StatusCode);
    }

    private static HttpClient PortalBrowser(AccountingOfficeApiFactory factory, ClaimsPrincipal principal)
    {
        var browser = Browser(factory);
        var options = factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
        var ticket = new AuthenticationTicket(principal, new AuthenticationProperties {
            IssuedUtc = DateTimeOffset.UtcNow, ExpiresUtc = DateTimeOffset.UtcNow.AddHours(1) }, IdentityConstants.ApplicationScheme);
        browser.DefaultRequestHeaders.Add("Cookie", options.Cookie.Name + "=" + options.TicketDataFormat.Protect(ticket));
        return browser;
    }
}
