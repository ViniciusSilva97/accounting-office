using System.Net;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Client_workspace_filters_the_authorized_list_and_preserves_the_selection()
    {
        await using var scenario = await OfficeScenario.CreateAsync();
        var colleague = scenario.Colleague;
        var list = WebUtility.HtmlDecode(await colleague.GetStringAsync(
            $"/clients?q=ficticio&selected={scenario.ClientId}"));

        Assert.Contains("Cliente fictício", list);
        Assert.DoesNotContain("Outra empresa fiscal", list);
        Assert.Contains($"q=ficticio&selected={scenario.ClientId}#client-summary", list);
        Assert.Contains($"/clients/{scenario.ClientId}?q=ficticio", list);
        Assert.Contains($"/clients/{scenario.ClientId}/requests", list);
        Assert.DoesNotContain("Novo cliente", list);

        var details = WebUtility.HtmlDecode(await colleague.GetStringAsync(
            $"/clients/{scenario.ClientId}?q=ficticio"));
        Assert.Contains($"/clients?selected={scenario.ClientId}&q=ficticio", details);

        var noAccess = WebUtility.HtmlDecode(await colleague.GetStringAsync("/clients?q=Outra+empresa+fiscal"));
        Assert.Contains("Nenhum cliente corresponde aos filtros", noAccess);
        Assert.DoesNotContain("id=\"client-summary\"", noAccess);

        var filteredOut = WebUtility.HtmlDecode(await colleague.GetStringAsync(
            $"/clients?status=Closed&selected={scenario.ClientId}"));
        Assert.Contains("Nenhum cliente corresponde aos filtros", filteredOut);

        var admin = WebUtility.HtmlDecode(await scenario.Admin.GetStringAsync("/clients"));
        Assert.Contains("Outra empresa fiscal", admin);
        Assert.Contains("Novo cliente", admin);
    }
}
