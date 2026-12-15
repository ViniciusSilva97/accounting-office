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
    public async Task Accounting_month_tracks_pending_items_and_records_the_reviewer()
    {
        await using var scenario = await OfficeScenario.CreateAsync(withOtherClient: false);
        var path = $"/clients/{scenario.ClientId}/accounting-month";
        const string period = "2026-12";
        var page = await scenario.Colleague.GetStringAsync(path + "?competencia=" + period);
        var token = ExtractAntiforgeryToken(page);

        Task<HttpResponseMessage> Post(string handler, params (string Name, string Value)[] fields)
        {
            var data = fields.ToDictionary(field => field.Name, field => field.Value);
            data["competencia"] = period;
            data["__RequestVerificationToken"] = token;
            return scenario.Colleague.PostAsync($"{path}?handler={handler}", new FormUrlEncodedContent(data));
        }

        var opens = await Task.WhenAll(Post("Open"), Post("Open"));
        foreach (var response in opens)
        {
            using (response)
                Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        }

        using var incompleteReview = await Post("Review");
        Assert.Equal(HttpStatusCode.OK, incompleteReview.StatusCode);
        Assert.Contains("Conclua o checklist", WebUtility.HtmlDecode(await incompleteReview.Content.ReadAsStringAsync()));
        foreach (var check in new[] { "Documents", "Bank", "Balances" })
        {
            using var checkedItem = await Post("Checklist", ("item", check), ("completed", "true"));
            Assert.Equal(HttpStatusCode.Redirect, checkedItem.StatusCode);
        }
        using var added = await Post("AddItem", ("title", "Conferir extrato fictício"));
        using var replayed = await Post("AddItem", ("title", "Conferir extrato fictício"));
        Assert.Equal(HttpStatusCode.Redirect, added.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, replayed.StatusCode);
        using var blocked = await Post("Review");
        Assert.Equal(HttpStatusCode.OK, blocked.StatusCode);

        await using var scope = scenario.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var pending = await db.Set<AccountingMonthItem>().AsNoTracking().SingleAsync(row => row.ClientId == scenario.ClientId);
        using var resolved = await Post("ResolveItem", ("itemId", pending.Id.ToString()));
        Assert.Equal(HttpStatusCode.Redirect, resolved.StatusCode);
        using var reviewed = await Post("Review");
        Assert.Equal(HttpStatusCode.Redirect, reviewed.StatusCode);
        using var repeatedReview = await Post("Review");
        Assert.Equal(HttpStatusCode.Redirect, repeatedReview.StatusCode);
        using var afterReview = await Post("Checklist", ("item", "Bank"), ("completed", "false"));
        Assert.Equal(HttpStatusCode.OK, afterReview.StatusCode);
        Assert.Contains("já foi revisada", WebUtility.HtmlDecode(await afterReview.Content.ReadAsStringAsync()));

        var month = await db.Set<AccountingMonth>().AsNoTracking().SingleAsync(row => row.ClientId == scenario.ClientId);
        Assert.Equal(new DateOnly(2026, 12, 1), month.Period);
        Assert.Equal(AccountingChecklist.All, month.Checklist);
        Assert.Equal(scenario.MemberId, month.ReviewedById);
        Assert.NotNull(month.ReviewedAt);
        page = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(path + "?competencia=" + period));
        Assert.Contains("Revisada por", page);
        Assert.Contains("Conferir extrato fictício", page);

        using var portal = await AppointmentPortalBrowserAsync(scenario.Factory, scenario.ClientId, scenario.ContactId);
        using var denied = await portal.GetAsync(path + "?competencia=" + period);
        Assert.Contains(denied.StatusCode, new[] { HttpStatusCode.Redirect, HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden });
    }
}
