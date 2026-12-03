using System.Net;
using System.Text.Json;
using AccountingOffice.Api.Integrations;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class OpenAiResponsesClientTests
{
    [Theory]
    [InlineData(false, "fixture-key", "fixture-model")]
    [InlineData(true, null, "fixture-model")]
    [InlineData(true, "fixture-key", null)]
    public async Task Requires_explicit_config_before_sending(bool enabled, string? key, string? model)
    {
        using var transport = new FixtureTransport();
        using var http = new HttpClient(transport);
        var client = new OpenAiResponsesClient(http, Config(enabled, key, model));

        await Assert.ThrowsAsync<InvalidOperationException>(() => client.GenerateTextAsync("Teste", default));
        Assert.Equal(0, transport.Calls);
    }

    [Fact]
    public async Task Sends_only_explicit_text_and_reads_completed_output()
    {
        using var transport = new FixtureTransport();
        using var http = new HttpClient(transport);
        var client = new OpenAiResponsesClient(http, Config(true, "fixture-key", "fixture-model"));

        Assert.Equal("Resposta fictícia", await client.GenerateTextAsync("Pergunta fictícia", default));
        Assert.Equal(1, transport.Calls);
    }

    private static IConfiguration Config(bool enabled, string? key, string? model) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["OpenAI:Enabled"] = enabled.ToString(),
            ["OpenAI:ApiKey"] = key,
            ["OpenAI:Model"] = model,
        }).Build();

    private sealed class FixtureTransport : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://api.openai.com/v1/responses", request.RequestUri?.AbsoluteUri);
            Assert.Equal("Bearer fixture-key", request.Headers.Authorization?.ToString());
            using var payload = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            Assert.Equal("Pergunta fictícia", payload.RootElement.GetProperty("input").GetString());
            Assert.Equal("fixture-model", payload.RootElement.GetProperty("model").GetString());
            Assert.False(payload.RootElement.GetProperty("store").GetBoolean());
            Assert.Equal(512, payload.RootElement.GetProperty("max_output_tokens").GetInt32());
            Assert.False(payload.RootElement.TryGetProperty("tools", out _));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    {"status":"completed","output":[{"type":"reasoning"},{"type":"message","content":[
                        {"type":"output_text","text":"Resposta fictícia"}]}]}
                    """),
            };
        }
    }
}
