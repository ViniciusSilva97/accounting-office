using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace AccountingOffice.Api.Integrations;

public sealed class OpenAiResponsesClient(HttpClient http, IConfiguration configuration)
{
    private static readonly Uri Endpoint = new("https://api.openai.com/v1/responses");

    public async Task<string?> GenerateTextAsync(string input, CancellationToken cancellationToken)
    {
        if (!configuration.GetValue<bool>("OpenAI:Enabled"))
            throw new InvalidOperationException("A integração com a OpenAI está desativada.");

        var model = configuration["OpenAI:Model"];
        var apiKey = configuration["OpenAI:ApiKey"];
        if (string.IsNullOrWhiteSpace(model) || string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("Configure a chave e o modelo da OpenAI no servidor.");

        ArgumentException.ThrowIfNullOrWhiteSpace(input);
        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = JsonContent.Create(new { model, input, store = false, max_output_tokens = 512 }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        using var response = await http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<ModelResponse>(cancellationToken: cancellationToken);
        if (result is not { Status: "completed", Output: { } output })
            return null;

        var text = string.Join("\n", output
            .Where(item => item.Type == "message")
            .SelectMany(item => item.Content ?? [])
            .Where(item => item.Type == "output_text")
            .Select(item => item.Text));
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    private sealed record ModelResponse(string? Status, OutputItem[]? Output);
    private sealed record OutputItem(string? Type, ContentItem[]? Content);
    private sealed record ContentItem(string? Type, string? Text);
}
