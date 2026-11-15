using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using AccountingOffice.Api.Video;
using AccountingOffice.Infrastructure.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Dedicated_video_hub_checks_origin_and_passively_retires_a_revoked_websocket_participant()
    {
        await using var s = await OfficeScenario.CreateAsync();
        var room = await AdmittedRoomAsync(s);
        Assert.DoesNotContain("Entrar na chamada", await s.Colleague.GetStringAsync($"/appointments/{room.Id}/room"));
        await using var factory = s.Factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration(configuration =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AppointmentVideo:Enabled"] = "true", ["AppointmentVideo:TurnUrls:0"] = "turn:relay.example:3478",
                ["AppointmentVideo:TurnSharedSecret"] = TestTurnSecret, ["Realtime:PublicOrigin"] = "https://localhost",
            })));
        using var browser = Browser(factory);
        using var anonymous = Browser(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/api/video/hub/negotiate?negotiateVersion=1", null)).StatusCode);
        var login = await Login(browser, "colega@example.com", "Colleague#2026");
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        var cookie = string.Join("; ", login.Headers.GetValues("Set-Cookie").Select(value => value.Split(';')[0]));
        using var originRequest = new HttpRequestMessage(HttpMethod.Post, "/api/video/hub/negotiate?negotiateVersion=1");
        originRequest.Headers.Add("Origin", "https://foreign.example");
        Assert.Equal(HttpStatusCode.Forbidden, (await browser.SendAsync(originRequest)).StatusCode);
        var page = await browser.GetStringAsync($"/appointments/{room.Id}/room");
        Assert.Contains("Entrar na chamada", page);
        Assert.DoesNotContain(TestTurnSecret, page);
        Assert.Contains("appointment-video.js", page);
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/appointment-video.js")).StatusCode);
        var client = factory.Server.CreateWebSocketClient();
        client.ConfigureRequest = request => { request.Headers.Cookie = cookie; request.Headers.Origin = "https://localhost"; };
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var socket = await client.ConnectAsync(new Uri("ws://localhost/api/video/hub"), timeout.Token);
        async Task Send(object data) => await socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(data) + "\u001e")),
            WebSocketMessageType.Text, true, timeout.Token);
        var pending = new Queue<string>();
        async Task<JsonElement> Receive(Func<JsonElement, bool> predicate)
        {
            var buffer = new byte[65536];
            while (true)
            {
                while (pending.TryDequeue(out var frame))
                {
                    using var json = JsonDocument.Parse(frame);
                    if (predicate(json.RootElement)) return json.RootElement.Clone();
                }
                var text = new StringBuilder(); WebSocketReceiveResult received;
                do
                {
                    received = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
                    Assert.NotEqual(WebSocketMessageType.Close, received.MessageType);
                    text.Append(Encoding.UTF8.GetString(buffer, 0, received.Count));
                } while (!received.EndOfMessage);
                foreach (var frame in text.ToString().Split('\u001e', StringSplitOptions.RemoveEmptyEntries)) pending.Enqueue(frame);
            }
        }
        await Send(new { protocol = "json", version = 1 });
        await Receive(frame => !frame.EnumerateObject().Any());
        await Send(new { type = 1, invocationId = "join", target = "Join", arguments = new object[] { room.Id } });
        var joined = await Receive(frame => frame.TryGetProperty("invocationId", out var id) && id.GetString() == "join");
        Assert.False(joined.TryGetProperty("error", out _));
        Assert.Equal("relay", joined.GetProperty("result").GetProperty("media").GetProperty("iceTransportPolicy").GetString());
        Assert.Single(factory.Services.GetRequiredService<VideoRoomRegistry>().Snapshot());
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await users.UpdateSecurityStampAsync((await users.FindByEmailAsync("colega@example.com"))!);
        }
        // No client heartbeat: the server's periodic revalidation must retire this established session.
        var closed = await Receive(frame => frame.TryGetProperty("target", out var target) && target.GetString() == "Closed");
        Assert.Equal(1, closed.GetProperty("type").GetInt32());
        Assert.Empty(factory.Services.GetRequiredService<VideoRoomRegistry>().Snapshot());
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.PostAsync("/api/video/hub/negotiate?negotiateVersion=1", null)).StatusCode);
        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Teste concluído", timeout.Token);
    }
}
