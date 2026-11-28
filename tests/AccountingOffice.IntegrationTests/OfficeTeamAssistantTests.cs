using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AccountingOffice.Domain.BusinessFiles;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    private static async Task VerifyAssistant(AccountingOfficeApiFactory factory,
        HttpClient admin, HttpClient colleague, Guid clientId)
    {
        const string path = "/assistant";
        const string summaryPath = "/assistant/office-summary";
        using var anonymous = Browser(factory);
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync(summaryPath)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await colleague.GetAsync(summaryPath)).StatusCode);
        Assert.Contains("Ligar assistente", await admin.GetStringAsync(path));
        Assert.DoesNotContain("Ligar assistente", await colleague.GetStringAsync(path));

        async Task<HttpResponseMessage> Post(HttpClient browser, string handler, string field, string value)
        {
            var page = await browser.GetStringAsync(path);
            return await browser.PostAsync(path + "?handler=" + handler,
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(page),
                    [field] = value,
                }));
        }

        const string question = "Como vejo os prazos fiscais?";
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(colleague, "Toggle", "enabled", "true")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Post(admin, "Ask", "Question", question)).StatusCode);
        Assert.Equal(0, factory.Assistant.Calls);
        Assert.Equal(HttpStatusCode.Redirect, (await Post(admin, "Toggle", "enabled", "true")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Post(admin, "Toggle", "enabled", "true")).StatusCode);
        var enabledPage = await colleague.GetStringAsync(path);
        Assert.Contains("Consultar o assistente", enabledPage);
        Assert.DoesNotContain("id=\"assistant-result-title\"", enabledPage);
        Assert.Contains(summaryPath, enabledPage);

        var reply = await Post(colleague, "Ask", "Question", question);
        Assert.Equal(HttpStatusCode.OK, reply.StatusCode);
        var answer = await reply.Content.ReadAsStringAsync();
        Assert.Contains("&lt;b&gt;Carteira fiscal&lt;/b&gt;", answer);
        Assert.DoesNotContain("<b>Carteira fiscal</b>", answer);
        Assert.True(answer.IndexOf("id=\"assistant-result-title\"", StringComparison.Ordinal)
            < answer.IndexOf("id=\"Question\"", StringComparison.Ordinal));
        Assert.Contains("Resposta do assistente", answer);
        using var payload = JsonDocument.Parse(factory.Assistant.LastRequest);
        Assert.Equal(0, payload.RootElement.GetProperty("keep_alive").GetInt32());
        Assert.Equal(question, payload.RootElement.GetProperty("messages")[1].GetProperty("content").GetString());
        var tools = payload.RootElement.GetProperty("tools").EnumerateArray()
            .Select(tool => tool.GetProperty("function").GetProperty("name").GetString()).ToArray();
        Assert.Equal(new[] { "listar_prazos_fiscais_proximos", "listar_prazos_fiscais_atrasados", "listar_prazos_fiscais_hoje" }, tools);
        Assert.DoesNotContain("Outra empresa fiscal", factory.Assistant.LastRequest);

        const string deadlineQuestion = "O que vence nos próximos sete dias?";
        factory.Clock.FixedNow = new DateTimeOffset(2026, 12, 1, 1, 0, 0, TimeSpan.Zero);
        try
        {
            var deadlines = await Post(colleague, "Deadlines", "ignored", "");
            Assert.Equal(HttpStatusCode.OK, deadlines.StatusCode);
            var html = await deadlines.Content.ReadAsStringAsync();
            Assert.Contains($"/clients/{clientId}/fiscal-routine?competencia=2025-01", html);
            Assert.DoesNotContain("Outra empresa fiscal", html);
            Assert.Equal(1, factory.Assistant.Calls);

            factory.Assistant.ToolName = "listar_prazos_fiscais_proximos";
            var queried = await Post(colleague, "Ask", "Question", deadlineQuestion);
            Assert.Equal(HttpStatusCode.OK, queried.StatusCode);
            var queriedHtml = await queried.Content.ReadAsStringAsync();
            Assert.Contains($"/clients/{clientId}/fiscal-routine?competencia=2025-01", queriedHtml);
            Assert.Contains($"/clients/{clientId}/fiscal-routine?competencia=2025-02", queriedHtml);
            Assert.DoesNotContain("Outra empresa fiscal", queriedHtml);
            Assert.DoesNotContain(clientId.ToString(), factory.Assistant.LastRequest);
            Assert.Equal(2, factory.Assistant.Calls);

            factory.Assistant.ToolResponsibility = "minhas";
            var mine = await Post(colleague, "Ask", "Question", "Quais dos meus prazos vencem nos próximos sete dias?");
            var mineHtml = await mine.Content.ReadAsStringAsync();
            Assert.Contains($"/clients/{clientId}/fiscal-routine?competencia=2025-01", mineHtml);
            Assert.DoesNotContain($"/clients/{clientId}/fiscal-routine?competencia=2025-02", mineHtml);
            Assert.Contains("responsabilidade=Mine", mineHtml);

            factory.Assistant.ToolResponsibility = "sem_responsavel";
            var unassigned = await Post(colleague, "Ask", "Question", "Quais prazos da semana estão sem responsável?");
            var unassignedHtml = await unassigned.Content.ReadAsStringAsync();
            Assert.Contains($"/clients/{clientId}/fiscal-routine?competencia=2025-02", unassignedHtml);
            Assert.DoesNotContain($"/clients/{clientId}/fiscal-routine?competencia=2025-01", unassignedHtml);
            Assert.DoesNotContain("Outra empresa fiscal", unassignedHtml);
            Assert.Contains("responsabilidade=Unassigned", unassignedHtml);

            var manual = await Post(colleague, "Deadlines", "responsabilidade", "Unassigned");
            var manualHtml = await manual.Content.ReadAsStringAsync();
            Assert.Contains($"/clients/{clientId}/fiscal-routine?competencia=2025-02", manualHtml);
            Assert.DoesNotContain($"/clients/{clientId}/fiscal-routine?competencia=2025-01", manualHtml);
            Assert.Equal(HttpStatusCode.BadRequest, (await Post(colleague, "Deadlines", "responsabilidade", "999")).StatusCode);

            factory.Assistant.ToolName = "listar_prazos_fiscais_atrasados";
            factory.Assistant.ToolResponsibility = "minhas";
            var overdue = await Post(colleague, "Ask", "Question", "Quais dos meus prazos estão atrasados?");
            var overdueHtml = await overdue.Content.ReadAsStringAsync();
            Assert.Contains($"/clients/{clientId}/fiscal-routine?competencia=2025-08", overdueHtml);
            Assert.DoesNotContain($"/clients/{clientId}/fiscal-routine?competencia=2025-04", overdueHtml);
            Assert.DoesNotContain($"/clients/{clientId}/fiscal-routine?competencia=2025-07", overdueHtml);
            Assert.DoesNotContain("Outra empresa fiscal", overdueHtml);
            Assert.Contains("atrasados=true", overdueHtml);
            Assert.Contains("responsabilidade=Mine", overdueHtml);

            var overdueManual = await Post(colleague, "Deadlines", "atrasados", "true");
            var overdueManualHtml = await overdueManual.Content.ReadAsStringAsync();
            Assert.Contains($"/clients/{clientId}/fiscal-routine?competencia=2025-08", overdueManualHtml);
            Assert.Contains($"/clients/{clientId}/fiscal-routine?competencia=2025-04", overdueManualHtml);
            Assert.DoesNotContain($"/clients/{clientId}/fiscal-routine?competencia=2025-01", overdueManualHtml);

            factory.Assistant.ToolName = "listar_prazos_fiscais_hoje";
            var today = await Post(colleague, "Ask", "Question", "Quais dos meus prazos vencem hoje?");
            var todayHtml = await today.Content.ReadAsStringAsync();
            Assert.Contains($"/clients/{clientId}/fiscal-routine?competencia=2025-01", todayHtml);
            Assert.DoesNotContain($"/clients/{clientId}/fiscal-routine?competencia=2025-02", todayHtml);
            Assert.DoesNotContain($"/clients/{clientId}/fiscal-routine?competencia=2025-09", todayHtml);
            Assert.DoesNotContain("Outra empresa fiscal", todayHtml);
            Assert.Contains("Ver na Carteira Fiscal", todayHtml);
            Assert.Contains("/clients/fiscal-routines?hoje=true&amp;responsabilidade=Mine", todayHtml);

            var manualToday = await Post(colleague, "Deadlines", "hoje", "true");
            var manualTodayHtml = await manualToday.Content.ReadAsStringAsync();
            Assert.Contains($"/clients/{clientId}/fiscal-routine?competencia=2025-01", manualTodayHtml);
            Assert.DoesNotContain($"/clients/{clientId}/fiscal-routine?competencia=2025-04", manualTodayHtml);
            Assert.DoesNotContain($"/clients/{clientId}/fiscal-routine?competencia=2025-09", manualTodayHtml);

            factory.Assistant.ToolResponsibility = "outro_usuario";
            var invalid = await Post(colleague, "Ask", "Question", deadlineQuestion);
            var invalidHtml = WebUtility.HtmlDecode(await invalid.Content.ReadAsStringAsync());
            Assert.Contains("Essa consulta não está disponível", invalidHtml);
            Assert.DoesNotContain($"/clients/{clientId}/fiscal-routine?", invalidHtml);

            factory.Assistant.ToolName = "exportar_clientes";
            var unknown = await Post(colleague, "Ask", "Question", deadlineQuestion);
            var unknownHtml = WebUtility.HtmlDecode(await unknown.Content.ReadAsStringAsync());
            Assert.Contains("Essa consulta não está disponível", unknownHtml);
            Assert.DoesNotContain($"/clients/{clientId}/fiscal-routine?", unknownHtml);

            await VerifyOfficeSummary(factory, admin, colleague, clientId, summaryPath);
        }
        finally
        {
            factory.Clock.FixedNow = null;
        }

        factory.Assistant.Available = false;
        var unavailable = await Post(colleague, "Ask", "Question", question);
        Assert.Contains("assistente local está indisponível",
            WebUtility.HtmlDecode(await unavailable.Content.ReadAsStringAsync()));
        factory.Assistant.Available = true;
        factory.Assistant.ToolName = "listar_prazos_fiscais_proximos";
        factory.Assistant.ToolResponsibility = "todos";
        factory.Assistant.BeforeReply = async () =>
            Assert.Equal(HttpStatusCode.Redirect, (await Post(admin, "Toggle", "enabled", "false")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Post(colleague, "Ask", "Question", deadlineQuestion)).StatusCode);
        var callsAtShutdown = factory.Assistant.Calls;
        Assert.Equal(HttpStatusCode.Redirect, (await Post(colleague, "Ask", "Question", question)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Post(colleague, "Deadlines", "ignored", "")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await colleague.GetAsync(summaryPath)).StatusCode);
        Assert.Equal(callsAtShutdown, factory.Assistant.Calls);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        Assert.False((await db.Offices.SingleAsync(office => office.LegalName == "Outro escritório")).AssistantEnabled);
        var audit = await db.AuditEvents.Where(row => row.Action == "office.assistant_setting_updated").ToListAsync();
        var recordedStates = audit.Select(row =>
        {
            using var metadata = JsonDocument.Parse(row.MetadataJson);
            return metadata.RootElement.GetProperty("enabled").GetBoolean();
        }).Order().ToArray();
        Assert.Equal(new[] { false, true }, recordedStates);
    }

    private static async Task VerifyOfficeSummary(AccountingOfficeApiFactory factory,
        HttpClient admin, HttpClient colleague, Guid clientId, string path)
    {
        Guid failedFileId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var client = await db.Clients.SingleAsync(row => row.Id == clientId);
            var other = await db.Clients.SingleAsync(row => row.LegalName == "Outra empresa fiscal");
            var member = await db.TeamMembers.SingleAsync(row => row.Email == "admin@example.com");
            var now = factory.Clock.FixedNow!.Value;

            BusinessFile AddFile(Guid ownerId, string name, char hash)
            {
                var file = BusinessFile.Create(client.OfficeId, ownerId, BusinessFileActorKind.OfficeMember,
                    member.Id, new StoredBusinessFileData($"business-files/{name}", name,
                        "application/xml", 512, new string(hash, 64)), now);
                db.Set<BusinessFile>().Add(file);
                return file;
            }

            var failed = AddFile(clientId, "falha-visivel.xml", 'a');
            failedFileId = failed.Id;
            failed.FailAnalysis(failed.BeginAnalysis("Teste", "1.0", now).Id, "Falha fictícia.", now);
            var hidden = AddFile(other.Id, "falha-outra-carteira.xml", 'b');
            hidden.FailAnalysis(hidden.BeginAnalysis("Teste", "1.0", now).Id, "Falha fictícia.", now);
            AddFile(clientId, "arquivo-na-fila.xml", 'c').Queue(now);
            await db.SaveChangesAsync();
        }

        var calls = factory.Assistant.Calls;
        factory.Assistant.Available = false;
        try
        {
            var response = await colleague.GetAsync(path);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
            Assert.Contains("Resumo do escritório", html);
            Assert.Contains($"/clients/{clientId}/fiscal-routine?competencia=2025-01", html);
            Assert.Contains($"/clients/{clientId}/fiscal-routine?competencia=2025-08", html);
            Assert.DoesNotContain($"/clients/{clientId}/fiscal-routine?competencia=2025-09", html);
            Assert.Contains($"/clients/{clientId}/requests#request-", html);
            Assert.Contains("Teste de menção", html);
            Assert.Contains($"/clients/{clientId}/business-files#file-{failedFileId}", html);
            Assert.Contains("falha-visivel.xml", html);
            Assert.DoesNotContain("arquivo-na-fila.xml", html);
            Assert.DoesNotContain("Outra empresa fiscal", html);
            Assert.DoesNotContain("falha-outra-carteira.xml", html);
            Assert.Contains("falha-outra-carteira.xml", await admin.GetStringAsync(path));
            Assert.Equal(calls, factory.Assistant.Calls);
        }
        finally
        {
            factory.Assistant.Available = true;
        }
    }

    private sealed class AssistantReplyHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public string LastRequest { get; private set; } = string.Empty;
        public bool Available { get; set; } = true;
        public string? ToolName { get; set; }
        public string ToolResponsibility { get; set; } = "todos";
        public Func<Task>? BeforeReply { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Assert.Equal("/api/chat", request.RequestUri?.AbsolutePath);
            LastRequest = await request.Content!.ReadAsStringAsync(ct);
            if (!Available)
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            if (BeforeReply is not null)
                await BeforeReply();
            if (ToolName is { } name)
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new
                    {
                        message = new
                        {
                            content = "",
                            tool_calls = new[]
                            {
                                new { function = new { name, arguments = new { responsabilidade = ToolResponsibility, officeId = "outro" } } },
                            },
                        },
                    }),
                };
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { message = new { content = "<b>Carteira fiscal</b>" } }),
            };
        }
    }
}
