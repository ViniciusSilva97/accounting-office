using System.Net;
using AccountingOffice.Application.Support;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Portal_inbox_opens_the_selected_conversation_with_role_specific_navigation()
    {
        await using var scenario = await OfficeScenario.CreateAsync(withOtherClient: false);
        await using var scope = scenario.Factory.Services.CreateAsyncScope();
        var open = scope.ServiceProvider.GetRequiredService<OpenSupportConversationHandler>();
        var first = await open.HandleAsync(new(
            scenario.ClientId, scenario.ContactId, "Primeira conversa",
            "Histórico da primeira conversa", null, null), default);
        var second = await open.HandleAsync(new(
            scenario.ClientId, scenario.ContactId, "Segunda conversa",
            "Histórico da segunda conversa", null, null), default);

        using var portal = await AppointmentPortalBrowserAsync(scenario.Factory, scenario.ClientId, scenario.ContactId);
        const string inbox = "/portal/support";
        var page = WebUtility.HtmlDecode(await portal.GetStringAsync($"{inbox}?conversationId={first.Id}"));
        Assert.Contains($"data-selected-conversation=\"{first.Id}\"", page);
        Assert.Contains($"href=\"{inbox}?conversationId={second.Id}\"", page);
        Assert.Contains("Histórico da primeira conversa", page);
        Assert.DoesNotContain("Histórico da segunda conversa", page);
        Assert.Contains("live-message-count", page);
        Assert.DoesNotContain("/office-summary", page);
        Assert.Equal(HttpStatusCode.NotFound, (await portal.GetAsync($"{inbox}?conversationId={Guid.NewGuid()}")).StatusCode);

        using var reply = await portal.PostAsync($"{inbox}?handler=Message", new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(page),
                ["conversationId"] = first.Id.ToString(),
                ["message"] = "Resposta pelo formulário da conversa selecionada.",
            }));
        Assert.Equal(HttpStatusCode.Redirect, reply.StatusCode);
        Assert.Equal($"{inbox}?conversationId={first.Id}", reply.Headers.Location?.OriginalString);
        Assert.Contains("Resposta pelo formulário da conversa selecionada.",
            WebUtility.HtmlDecode(await portal.GetStringAsync($"{inbox}?conversationId={first.Id}")));

        var office = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync("/dashboard"));
        Assert.Contains("Empreende Conecta", office);
        Assert.Contains("Carteira fiscal", office);
        Assert.Contains("href=\"/office-summary\"", office);
        Assert.DoesNotContain("Assistente IA", office);
        Assert.DoesNotContain("live-message-count", office);
        Assert.DoesNotContain("Equipe</a>", office);
    }
}
