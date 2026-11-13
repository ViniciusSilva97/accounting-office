using System.Net;
using System.Net.Http.Json;
using AccountingOffice.Api.Assistant;
using AccountingOffice.Api.Realtime;
using AccountingOffice.Application.Support;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Support;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    private static async Task VerifyOfficeMessageReads(AccountingOfficeApiFactory factory,
        HttpClient admin, HttpClient colleague, Guid adminId, Guid clientId, Guid contactId)
    {
        Guid oldest;
        Guid newest;
        Guid otherConversation;
        Guid otherClient;
        Guid outgoing;
        Guid colleagueUserId;
        Guid[] displayed;
        const string subject = "Leitura <b>por conta</b>";
        var seedTime = DateTimeOffset.UtcNow.AddDays(1);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var actor = await db.TeamMembers.SingleAsync(member => member.Id == adminId);
            var otherContact = await db.ClientContacts.SingleAsync(contact => contact.Email == "foreign-contact@example.com");
            otherClient = otherContact.ClientId;
            var time = seedTime;
            var threads = new List<SupportConversation>();
            for (var index = 0; index < 6; index++)
            {
                var thread = SupportConversation.Open(actor.OfficeId, clientId, contactId,
                    index == 5 ? subject : $"Leitura de teste {index}", "Mensagem inicial", null, null,
                    time.AddMinutes(index));
                thread.AddClientMessage(contactId, "Complemento do cliente", time.AddMinutes(index).AddSeconds(1));
                db.SupportConversations.Add(thread);
                threads.Add(thread);
            }
            oldest = threads[0].Id;
            var target = threads[^1];
            newest = target.Id;
            target.AddOfficeMessage(actor, "Resposta da equipe", time.AddHours(1));
            target.Close(actor, time.AddHours(2));
            target.Reopen(actor, time.AddHours(3));
            outgoing = target.Entries.Single(entry => entry.ActorKind == SupportActorKind.OfficeMember
                && entry.Type == SupportConversationEntryType.MessageAdded).Id;
            displayed = target.Entries.Where(entry => entry.ActorKind == SupportActorKind.ClientContact)
                .Select(entry => entry.Id).ToArray();
            var hidden = SupportConversation.Open(actor.OfficeId, otherClient, otherContact.Id,
                "Conversa reservada de outra carteira", "Mensagem reservada", null, null, time.AddDays(2));
            otherConversation = hidden.Id;
            db.SupportConversations.Add(hidden);
            await db.SaveChangesAsync();

            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var principals = scope.ServiceProvider.GetRequiredService<IUserClaimsPrincipalFactory<ApplicationUser>>();
            var user = (await users.FindByEmailAsync("colega@example.com"))!;
            colleagueUserId = user.Id;
            var principal = await principals.CreateAsync(user);
            var service = scope.ServiceProvider.GetRequiredService<OfficeMessageReadService>();
            var summary = await service.GetSummaryAsync(principal, default);
            Assert.True(summary.TotalMessages >= 12);
            Assert.Equal(5, summary.Conversations.Count);
            Assert.Equal(newest, summary.Conversations[0].ConversationId);
            Assert.Equal(2, summary.Conversations[0].Unread);
            Assert.DoesNotContain(summary.Conversations, row => row.ConversationId == oldest || row.ConversationId == otherConversation);
            var external = (await users.FindByEmailAsync("live@example.com"))!;
            var externalPrincipal = await principals.CreateAsync(external);
            await Assert.ThrowsAsync<DomainAuthorizationException>(() =>
                service.GetSummaryAsync(externalPrincipal, default));
            await scope.ServiceProvider.GetRequiredService<OfficeAssistantSettings>().SetEnabledAsync(adminId, true, default);
        }

        const string summaryPath = "/assistant/office-summary";
        var calls = factory.Assistant.Calls;
        var summaryHtml = await colleague.GetStringAsync(summaryPath);
        Assert.Contains($"/clients/{clientId}/support#conversation-{newest}", summaryHtml);
        Assert.DoesNotContain($"#conversation-{oldest}", summaryHtml);
        Assert.DoesNotContain("Conversa reservada", summaryHtml);
        Assert.Contains("Leitura &lt;b&gt;por conta&lt;/b&gt;", summaryHtml);
        Assert.DoesNotContain("<b>por conta</b>", summaryHtml);
        Assert.Contains("Conversa reservada", await admin.GetStringAsync(summaryPath));
        Assert.Equal(calls, factory.Assistant.Calls);

        var path = $"/clients/{clientId}/support";
        var page = await colleague.GetStringAsync(path);
        Assert.Contains($"id=\"conversation-{newest}\"", page);
        Assert.Contains("Marcar mensagens como lidas", page);
        Assert.Contains("data-read-messages", page);
        Assert.All(displayed, id => Assert.Contains($"value=\"{id}\"", page));
        var token = ExtractAntiforgeryToken(page);
        Guid fresh;
        factory.Clock.FixedNow = seedTime.AddDays(3);
        try
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var result = await scope.ServiceProvider.GetRequiredService<AddPortalSupportMessageHandler>()
                .HandleAsync(new(clientId, contactId, newest, "Mensagem que chegou depois da tela"), default);
            fresh = result.Entries.Single(entry => entry.Message == "Mensagem que chegou depois da tela").Id;
        }
        finally
        {
            factory.Clock.FixedNow = null;
        }
        var before = (await colleague.GetFromJsonAsync<LiveState>($"/api/live/state?clientId={clientId}"))!;
        Assert.Equal(HttpStatusCode.BadRequest, (await PostOfficeRead(colleague, clientId, newest, displayed, "")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostOfficeRead(colleague, clientId, newest, [], token)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostOfficeRead(colleague, clientId, newest, new Guid[201], token)).StatusCode);
        Assert.All(await Task.WhenAll(
            PostOfficeRead(colleague, clientId, newest, displayed, token),
            PostOfficeRead(colleague, clientId, newest, displayed, token)),
            response => Assert.Equal(HttpStatusCode.Redirect, response.StatusCode));
        var after = (await colleague.GetFromJsonAsync<LiveState>($"/api/live/state?clientId={clientId}"))!;
        Assert.NotEqual(before.Revision, after.Revision);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await PostOfficeRead(colleague, clientId, newest, [fresh, Guid.NewGuid()], token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await PostOfficeRead(colleague, clientId, newest, [outgoing], token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await PostOfficeRead(colleague, clientId, otherConversation, [fresh], token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await PostOfficeRead(colleague, otherClient, newest, [fresh], token)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var principals = scope.ServiceProvider.GetRequiredService<IUserClaimsPrincipalFactory<ApplicationUser>>();
            var service = scope.ServiceProvider.GetRequiredService<OfficeMessageReadService>();
            var principal = await principals.CreateAsync((await users.FindByEmailAsync("colega@example.com"))!);
            var own = await service.GetSummaryAsync(principal, default);
            Assert.Equal(1, own.Conversations.Single(row => row.ConversationId == newest).Unread);
            var adminPrincipal = await principals.CreateAsync((await users.FindByEmailAsync("admin@example.com"))!);
            var administrator = await service.GetSummaryAsync(adminPrincipal, default);
            Assert.Equal(3, administrator.Conversations.Single(row => row.ConversationId == newest).Unread);
            Assert.Equal(2, await db.Set<PortalMessageRead>().CountAsync(read =>
                read.UserId == colleagueUserId && displayed.Contains(read.EntryId)));
            Assert.False(await db.Set<PortalMessageRead>().AnyAsync(read =>
                read.UserId == colleagueUserId && read.EntryId == fresh));
        }
        Assert.Equal(HttpStatusCode.Redirect,
            (await PostOfficeRead(colleague, clientId, newest, [fresh], token)).StatusCode);
        Assert.DoesNotContain($"#conversation-{newest}", await colleague.GetStringAsync(summaryPath));
        Assert.Contains($"#conversation-{newest}", await admin.GetStringAsync(summaryPath));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var principals = scope.ServiceProvider.GetRequiredService<IUserClaimsPrincipalFactory<ApplicationUser>>();
            var service = scope.ServiceProvider.GetRequiredService<OfficeMessageReadService>();
            var member = await db.TeamMembers.SingleAsync(row => row.Email == "foreign@example.com");
            db.Entry(member).Property(row => row.IsActive).CurrentValue = true;
            await db.SaveChangesAsync();
            var foreign = new ApplicationUser
            {
                Id = Guid.NewGuid(), UserName = "foreign@example.com", Email = "foreign@example.com",
                EmailConfirmed = true, FullName = member.FullName, OfficeId = member.OfficeId,
                TeamMemberId = member.Id, Role = member.Role, UserKind = ApplicationUserKind.OfficeMember,
            };
            Assert.True((await users.CreateAsync(foreign)).Succeeded);
            var principal = await principals.CreateAsync(foreign);
            Assert.Equal(0, (await service.GetSummaryAsync(principal, default)).TotalMessages);
            await Assert.ThrowsAsync<DomainAuthorizationException>(() =>
                service.MarkReadAsync(principal, clientId, newest, [fresh], default));
            db.Entry(member).Property(row => row.IsActive).CurrentValue = false;
            await db.SaveChangesAsync();
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => service.GetSummaryAsync(principal, default));
            await scope.ServiceProvider.GetRequiredService<OfficeAssistantSettings>().SetEnabledAsync(adminId, false, default);
        }
    }

    private static async Task VerifyRevokedOfficeMessageReads(AccountingOfficeApiFactory factory,
        HttpClient colleague, Guid clientId)
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await colleague.GetAsync($"/clients/{clientId}/support")).StatusCode);
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var principals = scope.ServiceProvider.GetRequiredService<IUserClaimsPrincipalFactory<ApplicationUser>>();
        var principal = await principals.CreateAsync((await users.FindByEmailAsync("colega@example.com"))!);
        var service = scope.ServiceProvider.GetRequiredService<OfficeMessageReadService>();
        Assert.Equal(0, (await service.GetSummaryAsync(principal, default)).TotalMessages);
        await Assert.ThrowsAsync<DomainAuthorizationException>(() =>
            service.MarkReadAsync(principal, clientId, Guid.NewGuid(), [Guid.NewGuid()], default));
    }

    private static Task<HttpResponseMessage> PostOfficeRead(HttpClient browser, Guid clientId,
        Guid conversationId, Guid[] entryIds, string token) =>
        browser.PostAsync($"/clients/{clientId}/support?handler=ReadMessages", new FormUrlEncodedContent(
            new[]
            {
                new KeyValuePair<string, string>("__RequestVerificationToken", token),
                new KeyValuePair<string, string>("conversationId", conversationId.ToString()),
            }.Concat(entryIds.Select(id => new KeyValuePair<string, string>("entryIds", id.ToString())))));
}
