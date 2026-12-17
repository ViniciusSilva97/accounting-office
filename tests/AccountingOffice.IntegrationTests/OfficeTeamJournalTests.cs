using System.Net;
using AccountingOffice.Application.Accounting;
using AccountingOffice.Domain.Accounting;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Journal_keeps_a_balanced_entry_on_retry_and_blocks_new_entries_after_review()
    {
        await using var scenario = await OfficeScenario.CreateAsync();
        await using var scope = scenario.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<AccountingOfficeDbContext>();
        var months = services.GetRequiredService<IAccountingMonthService>();
        var accounts = services.GetRequiredService<IChartOfAccountsService>();
        var period = new DateOnly(2026, 12, 1);
        var actor = scenario.MemberId;
        var client = scenario.ClientId;
        await months.OpenAsync(actor, client, period, default);
        await accounts.AddStarterAccountsAsync(actor, client, default);
        var path = $"/clients/{client}/accounting-month/2026-12/journal";
        var token = ExtractAntiforgeryToken(await scenario.Colleague.GetStringAsync(path));

        Task<HttpResponseMessage> Post(Guid id, string date = "2026-12-16", string credit = "4.01",
            string amount = "155,90", Guid? evidence = null) =>
            scenario.Colleague.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["Form.Id"] = id.ToString(),
                ["Form.Date"] = date,
                ["Form.Description"] = "Venda recebida em caixa",
                ["Form.Debit"] = "1.01",
                ["Form.Credit"] = credit,
                ["Form.Amount"] = amount,
                ["Form.EvidenceId"] = evidence?.ToString() ?? "",
            }));

        using var wrongMonth = await Post(Guid.NewGuid(), date: "2027-01-01");
        using var sameAccount = await Post(Guid.NewGuid(), credit: "1.01");
        using var invalidEvidence = await Post(Guid.NewGuid(), evidence: Guid.NewGuid());
        Assert.Equal(HttpStatusCode.OK, wrongMonth.StatusCode);
        Assert.Equal(HttpStatusCode.OK, sameAccount.StatusCode);
        Assert.Equal(HttpStatusCode.OK, invalidEvidence.StatusCode);
        Assert.Empty(await db.Set<JournalEntry>().AsNoTracking().ToArrayAsync());

        var id = Guid.NewGuid();
        using var recorded = await Post(id);
        Assert.Equal(HttpStatusCode.Redirect, recorded.StatusCode);
        await accounts.SetActiveAsync(actor, client, "4.01", false, default);
        using var inactive = await Post(Guid.NewGuid());
        using var replay = await Post(id);
        using var changedReplay = await Post(id, amount: "200,00");
        Assert.Equal(HttpStatusCode.OK, inactive.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, replay.StatusCode);
        Assert.Equal(HttpStatusCode.OK, changedReplay.StatusCode);

        foreach (var item in new[] { AccountingChecklist.Documents, AccountingChecklist.Bank, AccountingChecklist.Balances })
            await months.SetChecklistItemAsync(actor, client, period, item, true, default);
        await months.ReviewAsync(actor, client, period, default);
        using var afterReview = await Post(Guid.NewGuid());
        Assert.Equal(HttpStatusCode.OK, afterReview.StatusCode);
        Assert.Contains("competência já foi revisada", WebUtility.HtmlDecode(await afterReview.Content.ReadAsStringAsync()));

        var entry = Assert.Single(await db.Set<JournalEntry>().AsNoTracking().ToArrayAsync());
        Assert.Equal(client, entry.ClientId);
        Assert.Equal("1.01", entry.DebitCode);
        Assert.Equal("4.01", entry.CreditCode);
        Assert.Equal(155.90m, entry.Amount);
        Assert.Equal(actor, entry.CreatedById);
        var journal = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(path));
        Assert.Contains("Venda recebida em caixa", journal);
        Assert.DoesNotContain("Registrar lançamento", journal);
    }

    [Fact]
    public async Task Journal_summarizes_debits_and_credits_and_filters_both_sides_of_an_inactive_account()
    {
        await using var scenario = await OfficeScenario.CreateAsync();
        await using var scope = scenario.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var months = services.GetRequiredService<IAccountingMonthService>();
        var accounts = services.GetRequiredService<IChartOfAccountsService>();
        var period = new DateOnly(2026, 12, 1);
        var actor = scenario.MemberId;
        var client = scenario.ClientId;
        await months.OpenAsync(actor, client, period, default);
        await months.OpenAsync(actor, client, period.AddMonths(1), default);
        await accounts.AddStarterAccountsAsync(actor, client, default);

        Task Record(DateOnly month, string description, string debit, string credit, decimal amount) =>
            months.RecordJournalEntryAsync(actor, client, month,
                new JournalEntryDraft(Guid.NewGuid(), month, description, debit, credit, amount, null), default);

        await Record(period, "Venda no caixa", "1.01", "4.01", 150m);
        await Record(period, "Depósito no banco", "1.02", "1.01", 50m);
        await Record(period, "Venda direta em banco", "1.02", "4.01", 25m);
        await Record(period.AddMonths(1), "Recebimento de janeiro", "1.01", "4.01", 900m);
        await accounts.SetActiveAsync(actor, client, "1.01", false, default);

        var path = $"/clients/{client}/accounting-month/2026-12/journal";
        var html = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(path));
        Assert.Contains("Movimentação por conta", html);
        Assert.Contains("225,00", html);
        Assert.Contains("100,00", html);
        Assert.Contains("devedor", html);
        Assert.Contains("credor", html);
        Assert.DoesNotContain("900,00", html);

        var filtered = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(path + "?conta=1.01"));
        Assert.Contains("1.01 · Caixa", filtered);
        Assert.Contains("Venda no caixa", filtered);
        Assert.Contains("Depósito no banco", filtered);
        Assert.Contains("225,00", filtered);
        Assert.DoesNotContain("Venda direta em banco", filtered);
        Assert.DoesNotContain("Recebimento de janeiro", filtered);
    }
}
