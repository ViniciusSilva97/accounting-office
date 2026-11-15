using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using AccountingOffice.Application.Appointments;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Theory]
    [InlineData("http://localhost", false)]
    [InlineData("https://192.168.3.4:8443", false)]
    [InlineData("https://192.168.3.4:8443", true)]
    public async Task Development_local_video_keeps_admission_and_authorization_and_closes_on_finish(string origin, bool groupEnabled)
    {
        await using var s = await OfficeScenario.CreateAsync();
        var room = await AdmittedRoomAsync(s, admit: false);
        await using var factory = s.Factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AppointmentVideo:GroupEnabled"] = groupEnabled.ToString(),
                ["AppointmentVideo:Enabled"] = "true", ["AppointmentVideo:LocalTesting"] = "true",
                ["Realtime:PublicOrigin"] = origin,
            }));
        });
        using var browser = Browser(factory); using var admin = Browser(factory);
        browser.BaseAddress = admin.BaseAddress = new Uri(origin);
        var login = await Login(browser, "colega@example.com", "Colleague#2026");
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Login(admin, "admin@example.com", "Admin#2026")).StatusCode);
        using var foreignOrigin = new HttpRequestMessage(HttpMethod.Post, "/api/video/hub/negotiate?negotiateVersion=1");
        foreignOrigin.Headers.Add("Origin", "https://foreign.example");
        Assert.Equal(HttpStatusCode.Forbidden, (await browser.SendAsync(foreignOrigin)).StatusCode);
        var path = $"/appointments/{room.Id}/room";
        Assert.Equal(HttpStatusCode.Forbidden, (await browser.GetAsync(path)).StatusCode);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IAppointmentReceptionService>().AdmitAsync(s.MemberId, room.Id, default);
        Assert.Contains("Ambiente de teste local", await browser.GetStringAsync(path));
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync(path)).StatusCode);
        var cookie = string.Join("; ", login.Headers.GetValues("Set-Cookie").Select(value => value.Split(';')[0]));
        var client = factory.Server.CreateWebSocketClient();
        client.ConfigureRequest = request => { request.Headers.Cookie = cookie; request.Headers.Origin = origin; };
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var socket = await client.ConnectAsync(new Uri(origin.Replace("https://", "wss://").Replace("http://", "ws://") + "/api/video/hub"), timeout.Token);
        async Task Send(object data) => await socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(data) + "\u001e")),
            WebSocketMessageType.Text, true, timeout.Token);
        var frames = new Queue<string>();
        async Task<JsonElement> Receive(Func<JsonElement, bool> predicate)
        {
            var buffer = new byte[8192];
            while (true)
            {
                while (frames.TryDequeue(out var frame))
                {
                    using var json = JsonDocument.Parse(frame);
                    if (predicate(json.RootElement)) return json.RootElement.Clone();
                }
                var received = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
                Assert.NotEqual(WebSocketMessageType.Close, received.MessageType);
                foreach (var frame in Encoding.UTF8.GetString(buffer, 0, received.Count).Split('\u001e', StringSplitOptions.RemoveEmptyEntries)) frames.Enqueue(frame);
            }
        }
        await Send(new { protocol = "json", version = 1 }); await Receive(frame => !frame.EnumerateObject().Any());
        await Send(new { type = 1, invocationId = "join-local", target = groupEnabled ? "JoinSession" : "Join", arguments = new object[] { room.Id } });
        var joined = await Receive(frame => frame.TryGetProperty("invocationId", out var id) && id.GetString() == "join-local");
        Assert.False(joined.TryGetProperty("error", out _));
        Assert.Equal(groupEnabled, joined.GetProperty("result").GetProperty("groupEnabled").GetBoolean());
        var media = joined.GetProperty("result").GetProperty("media");
        Assert.Equal("all", media.GetProperty("iceTransportPolicy").GetString()); Assert.Equal(0, media.GetProperty("iceServers").GetArrayLength());
        await using (var scope = s.Factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IAppointmentReceptionService>().FinishAsync(s.MemberId, room.Id, default);
        await Receive(frame => frame.TryGetProperty("target", out var target) && target.GetString() == "Closed");
        Assert.Equal(HttpStatusCode.Forbidden, (await browser.GetAsync(path)).StatusCode);
        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Teste local concluído", timeout.Token);
    }
}
