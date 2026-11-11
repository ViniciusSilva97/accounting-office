using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AccountingOffice.Application.Routines;

namespace AccountingOffice.Api.Assistant;

public sealed record AssistantReply(string? Text, FiscalResponsibility? UpcomingResponsibility = null);

public sealed class OllamaAssistantClient(HttpClient http, IConfiguration configuration)
{
    private const string UpcomingDeadlinesTool = "listar_prazos_fiscais_proximos";

    private const string Guide = """
        Você é o assistente de ajuda do Empreende Conecta. Responda em português do Brasil, em até cinco frases.
        Se o usuário pedir para ver o que vence nos próximos sete dias, chame a ferramenta listar_prazos_fiscais_proximos.
        Na ferramenta, use responsabilidade "minhas" para os prazos dele, "sem_responsavel" para rotinas sem responsável e "todos" para pedidos gerais.
        Se ele perguntar como consultar os prazos ou como usar uma tela, responda com o guia.
        Para outras perguntas de ajuda, use somente o guia. Se o assunto estiver fora dele, diga isso.

        Guia do sistema
        - Clientes → Carteira fiscal lista as rotinas de uma competência. Ver agenda de prazos seleciona o mês do prazo interno.
        - Próximos 7 dias mostra as rotinas abertas de hoje até seis dias adiante no fuso do escritório.
        - O filtro Responsável oferece Todos, Minhas rotinas e Sem responsável. Cada linha abre a competência correspondente.
        - Na rotina fiscal do cliente, Salvar planejamento grava o prazo interno e o responsável. Registre ou resolva pendências antes da liberação.
        - Administradores cadastram colaboradores e atribuem clientes na área Equipe.
        - Equipe → Estado dos serviços mostra a disponibilidade do banco de dados e da pesquisa.
        - Em Segurança, o usuário da equipe pode configurar a autenticação em duas etapas e guardar os códigos de recuperação.
        """;

    public async Task<AssistantReply?> AnswerAsync(string question, CancellationToken ct)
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
                tools = new[]
                {
                    new
                    {
                        type = "function",
                        function = new
                        {
                            name = UpcomingDeadlinesTool,
                            description = "Mostra as rotinas fiscais em aberto da carteira do usuário que vencem nos próximos sete dias.",
                            parameters = new
                            {
                                type = "object",
                                properties = new
                                {
                                    responsabilidade = new
                                    {
                                        type = "string",
                                        @enum = new[] { "todos", "minhas", "sem_responsavel" },
                                        description = "Filtro por responsável. Use todos para uma pergunta geral.",
                                    },
                                },
                                required = new[] { "responsabilidade" },
                                additionalProperties = false,
                            },
                        },
                    },
                },
                stream = false,
                think = false,
                keep_alive = 0,
                options = new { num_ctx = 4096, num_predict = 256, temperature = 0.2 },
            }, ct);
            if (!response.IsSuccessStatusCode)
                return null;

            var result = await response.Content.ReadFromJsonAsync<ChatResponse>(cancellationToken: ct);
            var message = result?.Message;
            if (message?.ToolCalls is { Length: > 0 } calls)
            {
                if (calls is [{ Function: { Name: UpcomingDeadlinesTool } function }])
                {
                    FiscalResponsibility? responsibility = function.Arguments?.Responsabilidade switch
                    {
                        "todos" => FiscalResponsibility.All,
                        "minhas" => FiscalResponsibility.Mine,
                        "sem_responsavel" => FiscalResponsibility.Unassigned,
                        _ => null,
                    };
                    if (responsibility.HasValue)
                        return new AssistantReply(null, responsibility);
                }

                return new AssistantReply("Essa consulta não está disponível. Escolha um responsável na seção Prazos fiscais para consultar a lista.");
            }

            return new AssistantReply(message?.Content?.Trim());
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
    private sealed record ChatMessage(
        string? Content,
        [property: JsonPropertyName("tool_calls")] ChatToolCall[]? ToolCalls);
    private sealed record ChatToolCall(ChatFunction? Function);
    private sealed record ChatFunction(string? Name, ChatArguments? Arguments);
    private sealed record ChatArguments(string? Responsabilidade);
}
