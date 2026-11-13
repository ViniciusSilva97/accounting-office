using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AccountingOffice.Api.Realtime;
using AccountingOffice.Application.Support;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    private static async Task VerifyLive(AccountingOfficeApiFactory factory, HttpClient admin, HttpClient colleague,
        Guid adminId, Guid memberId, Guid clientId, Guid contactId)
    {
        using var anonymous = Browser(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/live/state")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/api/live/hub/negotiate?negotiateVersion=1", null)).StatusCode);
        using var foreignOrigin = new HttpRequestMessage(HttpMethod.Get, "/api/live/state");
        foreignOrigin.Headers.Add("Origin", "https://untrusted.example");
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.SendAsync(foreignOrigin)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/manifest.webmanifest")).StatusCode);
        Assert.Contains("no-cache", (await admin.GetAsync("/sw.js")).Headers.CacheControl?.ToString() ?? "");
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/sounds/tone-1.mp3")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/live/message",
            new LiveMessageInput(Guid.NewGuid(), clientId, Guid.NewGuid(), "Teste"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/live/push",
            new PushInput("https://fcm.googleapis.com/test", "", ""))).StatusCode);
        var state = await colleague.GetFromJsonAsync<LiveState>("/api/live/state");
        Assert.NotNull(state);
        Assert.True(state.Unread > 0);
        Assert.Equal(64, state.Revision.Length);
        Assert.DoesNotContain("Confira os documentos", await colleague.GetStringAsync("/api/live/state"));
        Assert.Equal(HttpStatusCode.NotFound, (await colleague.GetAsync($"/api/live/state?clientId={Guid.NewGuid()}")).StatusCode);

        Guid liveConversationId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var db = services.GetRequiredService<AccountingOfficeDbContext>();
            var users = services.GetRequiredService<UserManager<ApplicationUser>>();
            var principals = services.GetRequiredService<IUserClaimsPrincipalFactory<ApplicationUser>>();
            var reader = services.GetRequiredService<LiveStateReader>();
            var officeUser = (await users.FindByEmailAsync("admin@example.com"))!;
            var principal = await principals.CreateAsync(officeUser);
            var external = new ApplicationUser { Id = Guid.NewGuid(), UserName = "live@example.com", Email = "live@example.com",
                EmailConfirmed = true, FullName = "Contato fictício", OfficeId = officeUser.OfficeId, ClientId = clientId,
                ClientContactId = contactId, UserKind = ApplicationUserKind.ClientContact, PortalAccessEnabled = true };
            Assert.True((await users.CreateAsync(external)).Succeeded);
            var externalPrincipal = await principals.CreateAsync(external);
            var before = await reader.ReadAsync(externalPrincipal, null, default);
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => reader.ReadAsync(externalPrincipal, Guid.NewGuid(), default));
            var conversation = await services.GetRequiredService<OpenSupportConversationHandler>().HandleAsync(
                new(clientId, contactId, "Conversa fictícia", "Preciso de ajuda", null, null), default);
            liveConversationId = conversation.Id;
            var input = new LiveMessageInput(Guid.NewGuid(), clientId, conversation.Id, "Resposta fictícia");
            var sender = services.GetRequiredService<LiveMessageService>();
            await sender.SendAsync(principal, input, default);
            await sender.SendAsync(principal, input, default);
            await Assert.ThrowsAsync<DomainValidationException>(() => sender.SendAsync(principal, input with { Message = "Outro conteúdo" }, default));
            Assert.Equal(2, await db.SupportConversationEntries.CountAsync(e => e.ConversationId == conversation.Id));
            var after = await reader.ReadAsync(externalPrincipal, null, default);
            Assert.NotEqual(before.Revision, after.Revision);
            Assert.NotNull(after.AlertAt);
            Assert.True(after.Unread > before.Unread);
            await sender.SendAsync(externalPrincipal, new(Guid.NewGuid(), null, conversation.Id, "Recebido"), default);
            await Assert.ThrowsAsync<DomainValidationException>(() => sender.SendAsync(principal, input with { RequestId = Guid.Empty }, default));
            await Assert.ThrowsAsync<DomainNotFoundException>(() => sender.SendAsync(principal, input with { RequestId = Guid.NewGuid(), ConversationId = Guid.NewGuid() }, default));

            var vapid = WebPush.VapidHelper.GenerateVapidKeys();
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
                ["WebPush:Enabled"] = "true", ["WebPush:PublicKey"] = vapid.PublicKey,
                ["WebPush:PrivateKey"] = vapid.PrivateKey, ["WebPush:Subject"] = "mailto:push@example.com" }).Build();
            var transport = new FakePushTransport();
            var push = ActivatorUtilities.CreateInstance<BrowserPushService>(services, config, (IHttpClientFactory)transport);
            Assert.True(push.Enabled);
            Assert.Equal(vapid.PublicKey, push.PublicKey);
            using var key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
            var point = key.ExportParameters(false).Q;
            var pushInput = new PushInput("https://fcm.googleapis.com/test-subscription",
                WebEncoders.Base64UrlEncode(new byte[] { 4 }.Concat(point.X!).Concat(point.Y!).ToArray()),
                WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(16)));
            Assert.True(BrowserPushService.IsValid(pushInput));
            foreach (var endpoint in new[] { "http://fcm.googleapis.com/a", "https://127.0.0.1/a", "https://fcm.googleapis.com.evil.example/a", "https://user@fcm.googleapis.com/a", "https://fcm.googleapis.com:444/a" })
                Assert.False(BrowserPushService.IsValid(pushInput with { Endpoint = endpoint }));
            Assert.False(BrowserPushService.IsValid(pushInput with { Auth = "!invalid" }));
            Assert.False(BrowserPushService.IsValid(pushInput with { P256dh = "" }));
            await Assert.ThrowsAsync<DomainValidationException>(() => push.SubscribeAsync(principal, pushInput with { Endpoint = "http://localhost" }, default));
            await push.SubscribeAsync(externalPrincipal, pushInput, default);
            await push.SubscribeAsync(externalPrincipal, pushInput, default);
            var saved = await db.BrowserPushSubscriptions.SingleAsync();
            Assert.DoesNotContain(pushInput.Endpoint, saved.ProtectedData);
            await Assert.ThrowsAsync<DomainValidationException>(() => push.SubscribeAsync(principal, pushInput, default));
            await push.DispatchOneAsync(default);
            Assert.Equal(0, transport.Sent); // enrollment does not alert historical messages
            await sender.SendAsync(principal, input with { RequestId = Guid.NewGuid(), Message = "Nova resposta" }, default);
            saved.NextAttemptAt = DateTimeOffset.UtcNow.AddSeconds(-1);
            await db.SaveChangesAsync();
            await push.DispatchOneAsync(default);
            Assert.Equal(1, transport.Sent);
            Assert.Equal(0, saved.Failures);
            transport.ResponseStatus = HttpStatusCode.TooManyRequests;
            await sender.SendAsync(principal, input with { RequestId = Guid.NewGuid(), Message = "Resposta para retry" }, default);
            saved.NextAttemptAt = DateTimeOffset.UtcNow.AddSeconds(-1);
            await db.SaveChangesAsync();
            await push.DispatchOneAsync(default);
            Assert.Equal(1, saved.Failures);
            Assert.True(saved.NextAttemptAt > DateTimeOffset.UtcNow);
            transport.ResponseStatus = HttpStatusCode.Gone;
            saved.NextAttemptAt = DateTimeOffset.UtcNow.AddSeconds(-1);
            await db.SaveChangesAsync();
            await push.DispatchOneAsync(default);
            Assert.Equal(0, await db.BrowserPushSubscriptions.CountAsync());
            transport.ResponseStatus = HttpStatusCode.Created;
            await push.SubscribeAsync(externalPrincipal, pushInput, default);
            saved = await db.BrowserPushSubscriptions.SingleAsync();
            await push.UnsubscribeAsync(principal, pushInput.Endpoint, default);
            Assert.Equal(1, await db.BrowserPushSubscriptions.CountAsync());
            external.PortalAccessEnabled = false;
            await users.UpdateAsync(external);
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => reader.ReadAsync(externalPrincipal, null, default));
            saved.NextAttemptAt = DateTimeOffset.UtcNow.AddSeconds(-1);
            await db.SaveChangesAsync();
            await push.DispatchOneAsync(default);
            Assert.Equal(0, await db.BrowserPushSubscriptions.CountAsync());
            external.PortalAccessEnabled = true;
            await users.UpdateAsync(external);
            await push.SubscribeAsync(externalPrincipal, pushInput, default);
            await push.UnsubscribeAsync(externalPrincipal, pushInput.Endpoint, default);
            Assert.Equal(0, await db.BrowserPushSubscriptions.CountAsync());
            await users.UpdateSecurityStampAsync(external);
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => reader.ReadAsync(externalPrincipal, null, default));
        }
        var httpInput = new LiveMessageInput(Guid.NewGuid(), clientId, liveConversationId, "Mensagem HTTP confirmada");
        var csrf = ExtractAntiforgeryToken(await admin.GetStringAsync($"/clients/{clientId}/support"));
        for (var retry = 0; retry < 2; retry++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/live/message") { Content = JsonContent.Create(httpInput) };
            request.Headers.Add("RequestVerificationToken", csrf);
            request.Headers.Add("Origin", "http://localhost");
            Assert.Equal(HttpStatusCode.NoContent, (await admin.SendAsync(request)).StatusCode);
        }
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            Assert.Equal(1, await db.SupportConversationEntries.CountAsync(e => e.ConversationId == liveConversationId && e.Message == httpInput.Message));
        }
        await VerifyPortalReadState(factory, admin, adminId, clientId, liveConversationId);
        await VerifyOfficeMessageReads(factory, admin, colleague, adminId, clientId, contactId);
        await VerifyOpenStreamRevocation(factory, colleague, memberId, clientId);
    }

    private static async Task VerifyOpenStreamRevocation(AccountingOfficeApiFactory factory, HttpClient colleague,
        Guid memberId, Guid clientId)
    {
        var login = await Login(colleague, "colega@example.com", "Colleague#2026");
        var cookie = string.Join("; ", login.Headers.GetValues("Set-Cookie").Select(value => value.Split(';')[0]));
        var client = factory.Server.CreateWebSocketClient();
        client.ConfigureRequest = request => request.Headers.Cookie = cookie;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var socket = await client.ConnectAsync(new Uri("ws://localhost/api/live/hub"), timeout.Token);
        async Task Send(string json) => await socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(json + "\u001e")), WebSocketMessageType.Text, true, timeout.Token);
        var buffer = new byte[8192];
        await Send("{\"protocol\":\"json\",\"version\":1}");
        var handshake = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
        Assert.Contains("{}", Encoding.UTF8.GetString(buffer, 0, handshake.Count));
        await Send(JsonSerializer.Serialize(new { type = 4, invocationId = "watch", target = "Watch", arguments = new object[] { clientId } }));
        var first = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
        Assert.Contains("revision", Encoding.UTF8.GetString(buffer, 0, first.Count));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await users.FindByEmailAsync("colega@example.com"))!;
            Assert.Equal(memberId, user.TeamMemberId);
            await users.UpdateSecurityStampAsync(user);
        }
        // A connection already established must stop after the stamp changes.
        var closed = false;
        try
        {
            while (!closed)
            {
                var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
                closed = result.MessageType == WebSocketMessageType.Close
                    || Encoding.UTF8.GetString(buffer, 0, result.Count).Contains("\"type\":7");
            }
        }
        catch (WebSocketException) { closed = true; }
        Assert.True(closed);
        Assert.Equal(HttpStatusCode.Unauthorized, (await colleague.GetAsync("/api/live/state")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Login(colleague, "colega@example.com", "Colleague#2026")).StatusCode);
    }

    private sealed class FakePushTransport : HttpMessageHandler, IHttpClientFactory
    {
        public int Sent { get; private set; }
        public HttpStatusCode ResponseStatus { get; set; } = HttpStatusCode.Created;
        public HttpClient CreateClient(string name) => new(this, false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Sent++;
            Assert.Equal("fcm.googleapis.com", request.RequestUri!.Host);
            Assert.Equal("60", request.Headers.GetValues("TTL").Single());
            return Task.FromResult(new HttpResponseMessage(ResponseStatus));
        }
    }
}

