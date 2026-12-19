using System.Net;
using AccountingOffice.Domain.Accounting;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Chart_of_accounts_preserves_client_codes_when_adding_starter_accounts()
    {
        await using var scenario = await OfficeScenario.CreateAsync();
        await using var scope = scenario.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var path = $"/clients/{scenario.ClientId}/chart-of-accounts";
        var token = ExtractAntiforgeryToken(await scenario.Colleague.GetStringAsync(path));
        var officeId = await db.TeamMembers.Where(row => row.Id == scenario.AdminId)
            .Select(row => row.OfficeId).SingleAsync();
        var otherClientId = await db.Clients.Where(row => row.OfficeId == officeId && row.Id != scenario.ClientId)
            .Select(row => row.Id).SingleAsync();
        using var outsidePortfolio = await scenario.Colleague.GetAsync($"/clients/{otherClientId}/chart-of-accounts");
        Assert.Equal(HttpStatusCode.Forbidden, outsidePortfolio.StatusCode);

        Task<HttpResponseMessage> Post(string handler, params (string Key, string Value)[] fields)
        {
            var data = fields.ToDictionary(field => field.Key, field => field.Value);
            data["__RequestVerificationToken"] = token;
            return scenario.Colleague.PostAsync($"{path}?handler={handler}", new FormUrlEncodedContent(data));
        }

        using var ownAccount = await Post("Create", ("code", "1.01"), ("name", "Caixa do balcão"), ("group", "Asset"));
        Assert.Equal(HttpStatusCode.Redirect, ownAccount.StatusCode);
        using var sameCode = await Post("Create", ("code", "1.01"), ("name", "Outro nome"), ("group", "Asset"));
        Assert.Equal(HttpStatusCode.OK, sameCode.StatusCode);
        Assert.Contains("Já existe uma conta", WebUtility.HtmlDecode(await sameCode.Content.ReadAsStringAsync()));
        using var invalidCode = await Post("Create", ("code", "1..02"), ("name", "Inválida"), ("group", "Asset"));
        Assert.Equal(HttpStatusCode.OK, invalidCode.StatusCode);

        using var seeded = await Post("Starter");
        using var seededAgain = await Post("Starter");
        Assert.Equal(HttpStatusCode.Redirect, seeded.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, seededAgain.StatusCode);
        using var disabled = await Post("SetActive", ("code", "1.01"), ("active", "false"));
        Assert.Equal(HttpStatusCode.Redirect, disabled.StatusCode);
        using var seededAfterDisable = await Post("Starter");
        Assert.Equal(HttpStatusCode.Redirect, seededAfterDisable.StatusCode);
        var accounts = await db.Set<LedgerAccount>().AsNoTracking()
            .Where(row => row.ClientId == scenario.ClientId).ToArrayAsync();
        Assert.Equal(12, accounts.Length);
        var cash = Assert.Single(accounts, row => row.Code == "1.01");
        Assert.Equal("Caixa do balcão", cash.Name);
        Assert.False(cash.IsActive);
        Assert.Equal(scenario.MemberId, cash.CreatedById);
        Assert.False(await db.Set<LedgerAccount>().AnyAsync(row => row.ClientId == otherClientId));

        using var enabled = await Post("SetActive", ("code", "1.01"), ("active", "true"));
        Assert.Equal(HttpStatusCode.Redirect, enabled.StatusCode);
        Assert.True(await db.Set<LedgerAccount>().AsNoTracking().Where(row => row.ClientId == scenario.ClientId && row.Code == "1.01")
            .Select(row => row.IsActive).SingleAsync());

        using var portal = await AppointmentPortalBrowserAsync(scenario.Factory, scenario.ClientId, scenario.ContactId);
        using var denied = await portal.GetAsync(path);
        Assert.Contains(denied.StatusCode, new[] { HttpStatusCode.Redirect, HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden });
    }
}
