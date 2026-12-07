using System.Net;
using AccountingOffice.Domain.Payroll;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Payroll_month_opens_once_and_records_the_external_processing_in_the_office()
    {
        await using var scenario = await OfficeScenario.CreateAsync(withOtherClient: false);
        var path = $"/clients/{scenario.ClientId}/payroll/months";
        const string period = "2026-12";
        var initial = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(path));
        Assert.Contains("Nenhuma competência da folha aberta", initial);
        var colleagueToken = ExtractAntiforgeryToken(initial);
        var adminToken = ExtractAntiforgeryToken(await scenario.Admin.GetStringAsync(path));

        Task<HttpResponseMessage> Post(HttpClient browser, string token, string handler, string value, string reference = "") =>
            browser.PostAsync($"{path}?handler={handler}", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["period"] = value,
                ["reference"] = reference,
                ["__RequestVerificationToken"] = token,
            }));

        using var invalid = await Post(scenario.Colleague, colleagueToken, "Open", "2026-13");
        Assert.Equal(HttpStatusCode.OK, invalid.StatusCode);
        Assert.Contains("Informe o mês e o ano da competência",
            WebUtility.HtmlDecode(await invalid.Content.ReadAsStringAsync()));
        using var missing = await Post(scenario.Colleague, colleagueToken, "RecordProcessing", period);
        Assert.Equal(HttpStatusCode.OK, missing.StatusCode);
        Assert.Contains("Abra a competência antes",
            WebUtility.HtmlDecode(await missing.Content.ReadAsStringAsync()));

        var opens = await Task.WhenAll(Post(scenario.Colleague, colleagueToken, "Open", period),
            Post(scenario.Admin, adminToken, "Open", period));
        foreach (var response in opens)
        {
            using (response)
            {
                Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
                Assert.Equal($"{path}#payroll-month-{period}", response.Headers.Location?.OriginalString);
            }
        }

        var pending = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(path));
        Assert.Contains("Aguardando processamento", pending);
        using var recorded = await Post(scenario.Colleague, colleagueToken, "RecordProcessing", period, "FOLHA-1226");
        Assert.Equal(HttpStatusCode.Redirect, recorded.StatusCode);
        using var repeated = await Post(scenario.Admin, adminToken, "RecordProcessing", period, "FOLHA-1226");
        Assert.Equal(HttpStatusCode.Redirect, repeated.StatusCode);
        using var conflict = await Post(scenario.Admin, adminToken, "RecordProcessing", period, "OUTRA-REFERENCIA");
        Assert.Equal(HttpStatusCode.OK, conflict.StatusCode);
        Assert.Contains("outra referência", WebUtility.HtmlDecode(await conflict.Content.ReadAsStringAsync()));

        await using var scope = scenario.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var month = await db.Set<PayrollMonth>().AsNoTracking().SingleAsync(row => row.ClientId == scenario.ClientId);
        Assert.Equal(new DateOnly(2026, 12, 1), month.Period);
        Assert.Equal(scenario.MemberId, month.ProcessedById);
        Assert.NotNull(month.ProcessedAt);
        Assert.Equal("FOLHA-1226", month.ExternalReference);
        var processed = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(path));
        Assert.Contains("Processamento externo registrado", processed);
        Assert.Contains("FOLHA-1226", processed);
        Assert.DoesNotContain("OUTRA-REFERENCIA", processed);

        using var portal = await AppointmentPortalBrowserAsync(scenario.Factory, scenario.ClientId, scenario.ContactId);
        using var denied = await portal.GetAsync(path);
        Assert.Contains(denied.StatusCode,
            new[] { HttpStatusCode.Redirect, HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden });
    }
}
