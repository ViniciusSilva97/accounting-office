using System.Net.Http.Json;
using System.Text.Json;

namespace AccountingOffice.Api.Assistant;

public sealed class OllamaAssistantClient(HttpClient http, IConfiguration configuration)
{
    private const string Guide = """
        Você é o assistente de ajuda do Empreende Conecta. Responda em português do Brasil, em até cinco frases.
        Use somente o guia abaixo. Se o guia não responder à pergunta, diga que o assunto não está no guia.
        Oriente sobre as telas. Para consultar prazos reais, indique o botão Consultar próximos 7 dias desta tela.

        Guia do sistema
        - Clientes → Carteira fiscal lista as rotinas de uma competência. Ver agenda de prazos seleciona o mês do prazo interno.
        - Próximos 7 dias mostra as rotinas abertas de hoje até seis dias adiante no fuso do escritório.
        - O filtro Responsável oferece Todos, Minhas rotinas e Sem responsável. Cada linha abre a competência correspondente.
        - Na rotina fiscal do cliente, Salvar planejamento grava o prazo interno e o responsável. Registre ou resolva pendências antes da liberação.
        - Administradores cadastram colaboradores e atribuem clientes na área Equipe.
        - Equipe → Estado dos serviços mostra a disponibilidade do banco de dados e da pesquisa.
        - Em Segurança, o usuário da equipe pode configurar a autenticação em duas etapas e guardar os códigos de recuperação.
        """;

    public async Task<string?> AnswerAsync(string question, CancellationToken ct)
    {
        if (http.BaseAddress is null)
            return null;

        try
        {
            using var response = await http.PostAsJsonAsync("api/chat", new
            {
                model = configuration["Assistant:Model"] ?? "qwen3.5:4b",
                messages = new[]
                {
                    new { role = "system", content = Guide },
                    new { role = "user", content = question },
                },
                stream = false,
                think = false,
                keep_alive = 0,
                options = new { num_ctx = 4096, num_predict = 256, temperature = 0.2 },
            }, ct);
            if (!response.IsSuccessStatusCode)
                return null;

            var result = await response.Content.ReadFromJsonAsync<ChatResponse>(cancellationToken: ct);
            return result?.Message?.Content?.Trim();
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }

    private sealed record ChatResponse(ChatMessage? Message);
    private sealed record ChatMessage(string? Content);
}
