using System.Net;
using AccountingOffice.Application.Accounting;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Annual_result_uses_each_month_saved_mapping_and_only_compares_complete_compatible_years()
    {
        await using var scenario = await OfficeScenario.CreateAsync();
        await using var scope = scenario.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var months = services.GetRequiredService<IAccountingMonthService>();
        var accounts = services.GetRequiredService<IChartOfAccountsService>();
        var db = services.GetRequiredService<AccountingOfficeDbContext>();
        var actor = scenario.MemberId;
        var client = scenario.ClientId;
        var start = new DateOnly(2026, 1, 1);
        var january = start.AddYears(1);
        var february = january.AddMonths(1);
        var december = january.AddMonths(11);
        await accounts.AddStarterAccountsAsync(actor, client, default);
        for (var i = 0; i < 23; i++)
            await months.OpenAsync(actor, client, start.AddMonths(i), default);
        await months.SaveFrameworkAsync(actor, client, start, 0, ReportingFramework.Tg1002, default);

        Task Record(DateOnly period, string debit, string credit, decimal amount) =>
            months.RecordJournalEntryAsync(actor, client, period,
                new JournalEntryDraft(Guid.NewGuid(), period, "Movimento de teste", debit, credit, amount, null), default);
        Task Save(DateOnly period, Dictionary<string, MicroLine> mapping) =>
            months.SaveMicroMappingAsync(actor, client, period, 0, mapping, ReportingFramework.Tg1002, default);
        Task<FrameworkTimeline> Timeline() => months.ReadFrameworksAsync(actor, client, january, default);
        async Task<AccountingYearStatement> Read(int year) =>
            await AccountingYearStatement.ReadAsync(months, actor, client, year, await Timeline(), default);

        await Record(start, "1.01", "4.01", 1000m);
        await Save(start, new() { ["4.01"] = MicroLine.Sales });
        await Record(january, "1.01", "4.01", 1000m);
        await Record(january, "5.02", "1.01", 100m);
        await Save(january, new() { ["4.01"] = MicroLine.Sales, ["5.02"] = MicroLine.Administration });
        await Record(february, "1.01", "4.01", 200m);
        await Record(february, "5.02", "1.01", 50m);

        var path = $"/clients/{client}/accounting-year/2027/result";
        async Task<string> Page() => WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(path));
        var pending = await Read(2027);
        Assert.False(pending.Complete);
        Assert.Equal(10, pending.ReadyMonths);
        Assert.Empty(pending.Rows);
        var pendingHtml = await Page();
        Assert.Contains("Classificação pendente", pendingHtml);
        Assert.Contains("Competência não aberta", pendingHtml);
        Assert.DoesNotContain("aria-label=\"Resultado anual\"", pendingHtml);

        await months.OpenAsync(actor, client, december, default);
        Assert.Equal(11, (await Read(2027)).ReadyMonths);
        await Save(february, new() { ["4.01"] = MicroLine.Sales, ["5.02"] = MicroLine.FinancialExpense });
        var current = await Read(2027);
        var previous = await Read(2026);
        Assert.True(current.Complete);
        Assert.True(current.CanCompare(previous));
        Assert.Equal(12, current.ReadyMonths);
        Assert.Equal(1200m, current.Rows.Single(row => row.Label == "Receita bruta").Amount);
        Assert.Equal(-100m, current.Rows.Single(row => row.Label == "Despesas administrativas").Amount);
        Assert.Equal(-50m, current.Rows.Single(row => row.Label == "Despesas financeiras").Amount);
        Assert.Equal(1050m, current.Rows.Last().Amount);
        Assert.Equal(1000m, previous.Rows.Last().Amount);
        Assert.Equal(0m, current.Months.Last().NetResult);
        var html = await Page();
        Assert.Contains("aria-label=\"Resultado anual\"", html);
        Assert.Contains("<th scope=\"col\">2026</th>", html);
        Assert.Contains("1.050,00", html);
        Assert.Contains("1.000,00", html);
        Assert.Contains("accounting-month/2027-02/result", html);

        var monthHtml = await scenario.Colleague.GetStringAsync($"/clients/{client}/accounting-month/2027-02/result");
        Assert.Contains(path, monthHtml);
        await Record(february, "1.01", "4.02", 20m);
        Assert.False((await Read(2027)).Complete);
        Assert.DoesNotContain("aria-label=\"Resultado anual\"", await Page());
        await months.SaveMicroMappingAsync(actor, client, february, 1, new Dictionary<string, MicroLine>
        {
            ["4.01"] = MicroLine.Sales, ["4.02"] = MicroLine.Sales, ["5.02"] = MicroLine.FinancialExpense
        }, ReportingFramework.Tg1002, default);
        Assert.Equal(1070m, (await Read(2027)).Rows.Last().Amount);
        await months.SaveFrameworkAsync(actor, client, january.AddMonths(6), 1, ReportingFramework.Tg1001, default);
        var mixed = await Read(2027);
        Assert.Equal(12, mixed.ReadyMonths);
        Assert.Null(mixed.Framework);
        Assert.False(mixed.Complete);
        Assert.False(mixed.CanCompare(previous));
        Assert.DoesNotContain("aria-label=\"Resultado anual\"", await Page());

        var officeId = await db.TeamMembers.Where(row => row.Id == scenario.AdminId)
            .Select(row => row.OfficeId).SingleAsync();
        var otherClient = await db.Clients.Where(row => row.OfficeId == officeId && row.Id != client)
            .Select(row => row.Id).SingleAsync();
        using var forbidden = await scenario.Colleague.GetAsync(path.Replace(client.ToString(), otherClient.ToString()));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var invalidYear = await scenario.Colleague.GetAsync(path.Replace("/2027/", "/10000/"));
        Assert.Equal(HttpStatusCode.NotFound, invalidYear.StatusCode);
    }
}
