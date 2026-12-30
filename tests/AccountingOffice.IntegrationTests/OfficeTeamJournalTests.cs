using System.Net;
using System.Text;
using AccountingOffice.Application.Accounting;
using AccountingOffice.Domain.Accounting;
using AccountingOffice.Domain.Common;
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

    [Fact]
    public async Task Journal_reversal_preserves_original_and_is_idempotent_with_an_inactive_account()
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
        var originalId = Guid.NewGuid();
        var remainingId = Guid.NewGuid();
        await months.OpenAsync(actor, client, period, default);
        await months.OpenAsync(actor, client, period.AddMonths(1), default);
        await accounts.AddStarterAccountsAsync(actor, client, default);
        await months.RecordJournalEntryAsync(actor, client, period,
            new JournalEntryDraft(originalId, period.AddDays(9), "Venda duplicada", "1.01", "4.01", 85.37m, null), default);
        await months.RecordJournalEntryAsync(actor, client, period,
            new JournalEntryDraft(remainingId, period, "Registro mantido", "1.02", "4.01", 5m, null), default);
        await accounts.SetActiveAsync(actor, client, "1.01", false, default);

        var path = $"/clients/{client}/accounting-month/2026-12/journal";
        var token = ExtractAntiforgeryToken(await scenario.Colleague.GetStringAsync(path));
        Task<HttpResponseMessage> Reverse(Guid id, string date = "2026-12-16", string reason = "Lançamento duplicado",
            string? journal = null) =>
            scenario.Colleague.PostAsync($"{journal ?? path}?handler=Reverse", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["Reversal.OriginalId"] = id.ToString(),
                ["Reversal.Date"] = date,
                ["Reversal.Reason"] = reason,
            }));

        using var earlier = await Reverse(originalId, date: "2026-12-09");
        using var noReason = await Reverse(originalId, reason: " ");
        using var wrongMonth = await Reverse(originalId, date: "2027-01-05", journal: path.Replace("2026-12", "2027-01"));
        Assert.Equal(HttpStatusCode.OK, earlier.StatusCode);
        Assert.Equal(HttpStatusCode.OK, noReason.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, wrongMonth.StatusCode);
        Assert.False(await db.Set<JournalEntry>().AnyAsync(row => row.ReversesId != null));

        var replies = await Task.WhenAll(Reverse(originalId), Reverse(originalId));
        using var first = replies[0];
        using var replay = replies[1];
        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, replay.StatusCode);
        var entry = await db.Set<JournalEntry>().AsNoTracking().SingleAsync(row => row.ReversesId == originalId);
        Assert.Equal("4.01", entry.DebitCode);
        Assert.Equal("1.01", entry.CreditCode);
        Assert.Equal(85.37m, entry.Amount);
        Assert.Equal("Lançamento duplicado", entry.Description);
        Assert.Equal(actor, entry.CreatedById);
        Assert.Equal("Venda duplicada", await db.Set<JournalEntry>().Where(row => row.Id == originalId)
            .Select(row => row.Description).SingleAsync());

        using var conflicting = await Reverse(originalId, reason: "Motivo diferente");
        using var reversalOfReversal = await Reverse(entry.Id);
        Assert.Equal(HttpStatusCode.OK, conflicting.StatusCode);
        Assert.Equal(HttpStatusCode.OK, reversalOfReversal.StatusCode);
        foreach (var item in new[] { AccountingChecklist.Documents, AccountingChecklist.Bank, AccountingChecklist.Balances })
            await months.SetChecklistItemAsync(actor, client, period, item, true, default);
        await months.ReviewAsync(actor, client, period, default);
        using var closed = await Reverse(remainingId);
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        Assert.Contains("competência já foi revisada", WebUtility.HtmlDecode(await closed.Content.ReadAsStringAsync()));

        var html = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(path));
        Assert.Contains($"#journal-entry-{entry.Id}", html);
        Assert.Contains($"#journal-entry-{originalId}", html);
        Assert.DoesNotContain("Registrar estorno", html);
        Assert.Equal(3, await db.Set<JournalEntry>().CountAsync());
    }

    [Fact]
    public async Task Journal_export_respects_the_account_and_office_access_and_preserves_reversal_links()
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
        var originalId = Guid.NewGuid();

        await months.OpenAsync(actor, client, period, default);
        await accounts.AddStarterAccountsAsync(actor, client, default);
        await months.RecordJournalEntryAsync(actor, client, period,
            new JournalEntryDraft(originalId, period, "=Venda; \"caixa\"", "1.01", "4.01", 155.90m, null), default);
        await months.RecordJournalEntryAsync(actor, client, period,
            new JournalEntryDraft(Guid.NewGuid(), period, "Venda no banco", "1.02", "4.01", 5m, null), default);
        await months.ReverseJournalEntryAsync(actor, client, period, originalId, period.AddDays(1), "Duplicidade", default);
        foreach (var item in new[] { AccountingChecklist.Documents, AccountingChecklist.Bank, AccountingChecklist.Balances })
            await months.SetChecklistItemAsync(actor, client, period, item, true, default);
        await months.ReviewAsync(actor, client, period, default);

        var url = $"/clients/{client}/accounting-month/2026-12/journal?handler=Export";
        using var response = await scenario.Colleague.GetAsync(url + "&conta=1.01");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("2026-12.csv", response.Content.Headers.ContentDisposition?.ToString() ?? "");
        var csv = Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync());
        Assert.StartsWith("\uFEFF", csv);
        Assert.Contains("\"'=Venda; \"\"caixa\"\"\"", csv);
        Assert.Contains($"\"155,90\";\"Lançamento\";\"{originalId}\"", csv);
        Assert.Contains($";\"{originalId}\";\"\";\"\"", csv);
        Assert.Contains("\"Duplicidade\"", csv);
        Assert.DoesNotContain("Venda no banco", csv);
        Assert.Contains("Venda no banco", await scenario.Colleague.GetStringAsync(url));

        var officeId = await db.TeamMembers.Where(row => row.Id == scenario.AdminId)
            .Select(row => row.OfficeId).SingleAsync();
        var otherClient = await db.Clients.Where(row => row.OfficeId == officeId && row.Id != client)
            .Select(row => row.Id).SingleAsync();
        using var outsidePortfolio = await scenario.Colleague.GetAsync(url.Replace(client.ToString(), otherClient.ToString()));
        Assert.Equal(HttpStatusCode.Forbidden, outsidePortfolio.StatusCode);
        using var unopened = await scenario.Colleague.GetAsync(url.Replace("2026-12", "2027-01"));
        Assert.Equal(HttpStatusCode.NotFound, unopened.StatusCode);
    }

    [Fact]
    public async Task Journal_filters_inclusive_dates_and_exports_only_the_visible_account_entries()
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
        await accounts.AddStarterAccountsAsync(actor, client, default);
        var originalId = Guid.NewGuid();
        await months.RecordJournalEntryAsync(actor, client, period,
            new JournalEntryDraft(originalId, period.AddDays(4), "Venda caixa início", "1.01", "4.01", 30m, null), default);
        await months.RecordJournalEntryAsync(actor, client, period,
            new JournalEntryDraft(Guid.NewGuid(), period.AddDays(5), "Venda somente banco", "1.02", "4.01", 20m, null), default);
        await months.RecordJournalEntryAsync(actor, client, period,
            new JournalEntryDraft(Guid.NewGuid(), period.AddDays(6), "Depósito final caixa", "1.02", "1.01", 10m, null), default);
        await months.ReverseJournalEntryAsync(actor, client, period, originalId, period.AddDays(7), "Estorno fora do intervalo", default);

        var path = $"/clients/{client}/accounting-month/2026-12/journal";
        const string filters = "conta=1.01&inicio=2026-12-05&fim=2026-12-07";
        var page = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync($"{path}?{filters}"));
        Assert.Contains("Venda caixa início", page);
        Assert.Contains("Depósito final caixa", page);
        Assert.Contains("Ver estorno", page);
        Assert.DoesNotContain("Venda somente banco", page);
        Assert.DoesNotContain("Estorno fora do intervalo", page);

        var csv = await scenario.Colleague.GetStringAsync($"{path}?handler=Export&{filters}");
        Assert.Contains("Venda caixa início", csv);
        Assert.Contains("Depósito final caixa", csv);
        Assert.DoesNotContain("Venda somente banco", csv);
        Assert.DoesNotContain("Estorno fora do intervalo", csv);

        var search = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync($"{path}?{filters}&busca=INICIO"));
        Assert.Contains("Venda caixa início", search);
        Assert.DoesNotContain("Depósito final caixa", search);
        Assert.DoesNotContain("Estorno fora do intervalo", search);
        var searchedCsv = await scenario.Colleague.GetStringAsync($"{path}?handler=Export&{filters}&busca=INICIO");
        Assert.Contains("Venda caixa início", searchedCsv);
        Assert.DoesNotContain("Depósito final caixa", searchedCsv);

        using var invalid = await scenario.Colleague.GetAsync($"{path}?handler=Export&inicio=2026-12-08&fim=2026-12-05");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task Journal_balance_carries_prior_entries_and_keeps_hidden_movements_in_the_running_balance()
    {
        await using var scenario = await OfficeScenario.CreateAsync();
        await using var scope = scenario.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var months = services.GetRequiredService<IAccountingMonthService>();
        var accounts = services.GetRequiredService<IChartOfAccountsService>();
        var period = new DateOnly(2026, 12, 1);
        var actor = scenario.MemberId;
        var client = scenario.ClientId;
        await accounts.AddStarterAccountsAsync(actor, client, default);
        foreach (var month in new[] { period.AddMonths(-1), period, period.AddMonths(1) })
            await months.OpenAsync(actor, client, month, default);

        Task Record(DateOnly date, string title, string debit, string credit, decimal amount) =>
            months.RecordJournalEntryAsync(actor, client, new DateOnly(date.Year, date.Month, 1),
                new JournalEntryDraft(Guid.NewGuid(), date, title, debit, credit, amount, null), default);

        await Record(period.AddDays(-4), "Recebimento anterior", "1.01", "4.01", 100m);
        await Record(period.AddDays(-3), "Repasse anterior", "1.02", "1.01", 25m);
        await Record(period.AddDays(6), "Venda visível", "1.01", "4.01", 20m);
        await Record(period.AddDays(2), "Repasse antes do filtro", "1.02", "1.01", 30m);
        await Record(period.AddDays(9), "Recebimento após o filtro", "1.01", "4.01", 7m);
        await Record(period.AddMonths(1), "Movimento do próximo mês", "1.01", "4.01", 900m);
        await accounts.SetActiveAsync(actor, client, "1.01", false, default);

        var view = await months.ReadJournalAsync(actor, client, period, "1.01", default);
        var balance = Assert.IsType<JournalAccountBalance>(view.AccountBalance);
        Assert.Equal(75m, balance.OpeningNetDebit);
        Assert.Equal(72m, balance.ClosingNetDebit);
        var visible = Assert.Single(view.Entries, entry => entry.Description == "Venda visível");
        Assert.Equal(65m, balance.NetDebitAfterEntry[visible.Id]);
        Assert.Equal(3, balance.NetDebitAfterEntry.Count);

        var path = $"/clients/{client}/accounting-month/2026-12/journal";
        var html = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(path + "?conta=1.01&inicio=2026-12-07&fim=2026-12-07"));
        Assert.Contains("Saldo de abertura", html);
        Assert.Contains("75,00 devedor", html);
        Assert.Contains("65,00 devedor", html);
        Assert.Contains("72,00 devedor", html);
        Assert.DoesNotContain("Repasse antes do filtro", html);
        Assert.DoesNotContain("Movimento do próximo mês", html);
        Assert.DoesNotContain("Saldo acumulado da conta", await scenario.Colleague.GetStringAsync(path));
    }

    [Fact]
    public async Task Trial_balance_includes_prior_balances_and_reversals_for_the_selected_client()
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
        var officeId = await db.TeamMembers.Where(row => row.Id == scenario.AdminId)
            .Select(row => row.OfficeId).SingleAsync();
        var other = await db.Clients.Where(row => row.OfficeId == officeId && row.Id != client)
            .Select(row => row.Id).SingleAsync();

        await accounts.AddStarterAccountsAsync(actor, client, default);
        await accounts.AddStarterAccountsAsync(scenario.AdminId, other, default);
        await months.OpenAsync(scenario.AdminId, other, period.AddMonths(-1), default);
        foreach (var month in new[] { period.AddMonths(-1), period, period.AddMonths(1) })
            await months.OpenAsync(actor, client, month, default);

        Task Record(DateOnly month, Guid id, string debit, string credit, decimal amount) =>
            months.RecordJournalEntryAsync(actor, client, month,
                new JournalEntryDraft(id, month, "Movimento de teste", debit, credit, amount, null), default);

        await months.RecordJournalEntryAsync(scenario.AdminId, other, period.AddMonths(-1),
            new JournalEntryDraft(Guid.NewGuid(), period.AddMonths(-1), "Venda de outro cliente", "1.01", "4.01", 600m, null),
            default);
        await Record(period.AddMonths(-1), Guid.NewGuid(), "1.01", "4.01", 100m);
        await Record(period, Guid.NewGuid(), "1.01", "4.01", 20m);
        var expense = Guid.NewGuid();
        await Record(period, expense, "5.02", "1.01", 10m);
        await months.ReverseJournalEntryAsync(actor, client, period, expense, period.AddDays(5), "Duplicidade", default);
        await Record(period.AddMonths(1), Guid.NewGuid(), "1.01", "4.01", 900m);
        await accounts.SetActiveAsync(actor, client, "1.01", false, default);

        var report = await months.ReadTrialBalanceAsync(actor, client, period, default);
        Assert.True(report.HasMonth);
        Assert.Equal(100m, report.OpeningDebits);
        Assert.Equal(100m, report.OpeningCredits);
        Assert.Equal(40m, report.Debits);
        Assert.Equal(40m, report.Credits);
        Assert.Equal(120m, report.ClosingDebits);
        Assert.Equal(120m, report.ClosingCredits);
        var cash = Assert.Single(report.Accounts, account => account.Code == "1.01");
        Assert.False(cash.IsActive);
        Assert.Equal(120m, cash.ClosingNetDebit);
        Assert.Equal(0m, Assert.Single(report.Accounts, account => account.Code == "5.02").ClosingNetDebit);

        var url = $"/clients/{client}/accounting-month/2026-12/trial-balance";
        var html = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(url));
        Assert.Contains("Balancete de conferência", html);
        Assert.Contains("1.01 · Caixa", html);
        Assert.Contains("Inativa", html);
        Assert.Contains("conta=1.01", html);
        Assert.Contains("Exportar balancete (CSV)", html);

        using var exported = await scenario.Colleague.GetAsync(url + "?handler=Export");
        Assert.Equal(HttpStatusCode.OK, exported.StatusCode);
        Assert.Equal("text/csv", exported.Content.Headers.ContentType?.MediaType);
        Assert.Contains("2026-12.csv", exported.Content.Headers.ContentDisposition?.ToString() ?? "");
        var csv = Encoding.UTF8.GetString(await exported.Content.ReadAsByteArrayAsync());
        Assert.StartsWith("\uFEFF", csv);
        Assert.Contains("\"1.01\";\"Caixa\";\"Ativo\";\"Inativa\";\"100,00\";\"0,00\";\"30,00\";\"10,00\";\"120,00\";\"0,00\"", csv);
        Assert.Contains("\"Totais\";\"\";\"\";\"100,00\";\"100,00\";\"40,00\";\"40,00\";\"120,00\";\"120,00\"", csv);
        Assert.DoesNotContain("900,00", csv);

        using var forbidden = await scenario.Colleague.GetAsync(url.Replace(client.ToString(), other.ToString()));
        using var forbiddenExport = await scenario.Colleague.GetAsync(url.Replace(client.ToString(), other.ToString()) + "?handler=Export");
        using var unopenedExport = await scenario.Colleague.GetAsync(url.Replace("2026-12", "2027-02") + "?handler=Export");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenExport.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unopenedExport.StatusCode);
    }

    [Fact]
    public async Task Monthly_result_uses_only_current_revenue_and_expense_movements()
    {
        await using var scenario = await OfficeScenario.CreateAsync();
        await using var scope = scenario.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var months = services.GetRequiredService<IAccountingMonthService>();
        var accounts = services.GetRequiredService<IChartOfAccountsService>();
        var period = new DateOnly(2026, 12, 1);
        var actor = scenario.MemberId;
        var client = scenario.ClientId;
        await accounts.AddStarterAccountsAsync(actor, client, default);
        await months.OpenAsync(actor, client, period.AddMonths(-1), default);
        await months.OpenAsync(actor, client, period, default);

        Task Record(DateOnly month, Guid id, string debit, string credit, decimal amount) =>
            months.RecordJournalEntryAsync(actor, client, month,
                new JournalEntryDraft(id, month, "Movimento de teste", debit, credit, amount, null), default);

        await Record(period.AddMonths(-1), Guid.NewGuid(), "1.01", "4.01", 1000m);
        await Record(period, Guid.NewGuid(), "1.01", "4.01", 240m);
        var reversedRevenue = Guid.NewGuid();
        await Record(period, reversedRevenue, "1.01", "4.01", 60m);
        await months.ReverseJournalEntryAsync(actor, client, period, reversedRevenue, period.AddDays(2), "Venda duplicada", default);
        await Record(period, Guid.NewGuid(), "5.02", "1.01", 55m);
        var reversedCost = Guid.NewGuid();
        await Record(period, reversedCost, "5.01", "1.01", 15m);
        await months.ReverseJournalEntryAsync(actor, client, period, reversedCost, period.AddDays(3), "Custo duplicado", default);
        await Record(period, Guid.NewGuid(), "1.02", "1.01", 80m);
        await accounts.SetActiveAsync(actor, client, "5.01", false, default);

        var trialBalance = await months.ReadTrialBalanceAsync(actor, client, period, default);
        var report = AccountingPeriodResult.From(trialBalance);
        Assert.Equal(240m, report.RevenueTotal);
        Assert.Equal(55m, report.CostAndExpenseTotal);
        Assert.Equal(185m, report.NetResult);
        var categories = new Dictionary<string, ResultCategory>
        {
            ["4.01"] = ResultCategory.Operating,
            ["5.02"] = ResultCategory.Operating
        };
        Assert.Null(ClassifiedResult.From(report, categories).NetProfit);
        categories["5.01"] = ResultCategory.Operating;
        var classified = ClassifiedResult.From(report, categories);
        Assert.Equal(185m, classified.OperatingProfit);
        Assert.Equal(report.NetResult, classified.NetProfit);

        var preview = IncomeStatementPreview.From(report);
        Assert.Equal(240m, preview.GrossResult);
        Assert.Equal(55m, preview.AdministrativeExpenses);
        Assert.Equal(0m, preview.MerchandiseCost);
        Assert.Empty(preview.Unmapped);
        var custom = IncomeStatementPreview.From(report with
        {
            CostsAndExpenses = [new PeriodResultAccount("5.01", "Aluguel", true, 55m)]
        });
        Assert.Null(custom.GrossResult);
        Assert.Equal("Aluguel", Assert.Single(custom.Unmapped).Name);
        Assert.Equal(0m, custom.MerchandiseCost);
        Assert.Equal("4.01", Assert.Single(report.Revenues).Code);
        var cost = Assert.Single(report.CostsAndExpenses, account => account.Code == "5.01");
        Assert.Equal(0m, cost.Amount);
        Assert.False(cost.IsActive);

        var path = $"/clients/{client}/accounting-month/2026-12/result";
        var html = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(path));
        Assert.Contains("Resultado da competência", html);
        Assert.Contains("Simular DRE por categoria", html);
        Assert.Contains("Prévia da DRE", html);
        Assert.Contains("Resultado bruto estimado", html);
        Assert.DoesNotContain("Pendente de classificação", html);
        Assert.Contains("185,00", html);
        Assert.Contains("conta=4.01", html);
        Assert.Contains("Inativa", html);
        Assert.DoesNotContain("1.02 · Bancos", html);
        Assert.Contains("Comparação com a competência anterior", html);
        Assert.Contains("/accounting-month/2026-11/result", html);
        Assert.Contains("1.000,00", html);
        Assert.Contains("815,00", html);

        var previous = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(path.Replace("2026-12", "2026-11")));
        Assert.Contains("A competência de 10/2026 ainda precisa ser aberta", previous);

        using var export = await scenario.Colleague.GetAsync(path + "?handler=Export");
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        Assert.Equal("text/csv", export.Content.Headers.ContentType?.MediaType);
        Assert.Contains("2026-12.csv", export.Content.Headers.ContentDisposition?.ToString() ?? "");
        var csv = Encoding.UTF8.GetString(await export.Content.ReadAsByteArrayAsync());
        Assert.StartsWith("\uFEFF", csv);
        Assert.Contains("\"Resumo\";\"\";\"Resultado\";\"1000,00\";\"185,00\";\"-815,00\"", csv);
        Assert.Contains("\"Custos e despesas\";\"5.02\"", csv);
        Assert.DoesNotContain("\"1.02\";\"Bancos\"", csv);

        var withoutPrevious = await scenario.Colleague.GetStringAsync(path.Replace("2026-12", "2026-11") + "?handler=Export");
        Assert.Contains("\"Resumo\";\"\";\"Resultado\";\"\";\"1000,00\";\"\"", withoutPrevious);
        using var unopened = await scenario.Colleague.GetAsync(path.Replace("2026-12", "2027-01") + "?handler=Export");
        Assert.Equal(HttpStatusCode.NotFound, unopened.StatusCode);

        Task Save(int version) => months.SaveClassificationAsync(actor, client, period, version, categories, default);
        Task<ResultClassification> Read() => months.ReadClassificationAsync(actor, client, period, default);
        await Save(0);
        Assert.Equal(1, (await Read()).Revision);
        await Save(1);
        Assert.Equal(1, (await Read()).Revision);
        Assert.Equal(0, (await months.ReadClassificationAsync(actor, client, period.AddMonths(-1), default)).Revision);

        categories["5.02"] = ResultCategory.Financing;
        await Assert.ThrowsAsync<DomainConflictException>(() => Save(0));
        await Save(1);
        var updated = await Read();
        Assert.Equal(2, updated.Revision);
        Assert.Equal(ResultCategory.Financing, updated.Categories["5.02"]);
        categories.Remove("5.02");
        await Assert.ThrowsAsync<DomainValidationException>(() => Save(2));
        categories["5.02"] = ResultCategory.Operating;
        var november = period.AddMonths(-1);
        Task<FrameworkTimeline> Timeline() => months.ReadFrameworksAsync(actor, client, period, default);
        Task Configure(DateOnly from, int revision, ReportingFramework model) =>
            months.SaveFrameworkAsync(actor, client, from, revision, model, default);
        Assert.Null((await Timeline()).At(period));
        var lines = new Dictionary<string, MicroLine>
        {
            ["4.01"] = MicroLine.Sales,
            ["5.02"] = MicroLine.Administration
        };
        Task SaveMicro(int revision) => months.SaveMicroMappingAsync(actor, client, period, revision, lines, ReportingFramework.Tg1002, default);
        Assert.Empty(MicroStatement.From(report, lines).Rows);
        await Assert.ThrowsAsync<DomainConflictException>(() => SaveMicro(0));
        await Configure(november, 0, ReportingFramework.Tg1002);
        await Assert.ThrowsAsync<DomainValidationException>(() => SaveMicro(0));
        lines["5.01"] = MicroLine.Merchandise;
        await SaveMicro(0);
        await SaveMicro(1);
        await Assert.ThrowsAsync<DomainConflictException>(() => SaveMicro(0));
        var micro = await months.ReadMicroMappingAsync(actor, client, period, ReportingFramework.Tg1002, default);
        Assert.Equal(1, micro.Revision);
        Assert.Equal(0, (await months.ReadMicroMappingAsync(actor, client, november, ReportingFramework.Tg1002, default)).Revision);
        Assert.Equal(2, (await Read()).Revision);
        var statement = MicroStatement.From(report, micro.Lines);
        Assert.Empty(statement.Pending);
        Assert.Equal(240m, statement.Rows.Single(row => row.Label == "Resultado bruto").Amount);
        Assert.Equal(report.NetResult, statement.Rows.Last().Amount);
        var microHtml = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(path));
        Assert.Contains("DRE mensal · Microentidades", microHtml);
        Assert.Contains("Lucro ou prejuízo líquido", microHtml);
        var microPrint = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(
            path + "?handler=PrintSimplified&framework=Tg1002&revision=1"));
        Assert.Contains("NBC TG 1002", microPrint);
        Assert.Contains("Composição por conta", microPrint);
        Assert.Contains("185,00", microPrint);
        Assert.Contains("Sem mês anterior comparável", microPrint);
        Assert.DoesNotContain("<form", microPrint);
        using var invalidMicroPrint = await scenario.Colleague.GetAsync(
            path + "?handler=PrintSimplified&framework=Tg1002&revision=2");
        Assert.Equal(HttpStatusCode.Conflict, invalidMicroPrint.StatusCode);
        Assert.Null((await Timeline()).At(november.AddMonths(-1)));
        Assert.Equal(ReportingFramework.Tg1002, (await Timeline()).At(period)?.Model);
        await Configure(november, 1, ReportingFramework.Tg1002);
        Assert.Equal(1, (await Timeline()).Revision);
        await Assert.ThrowsAsync<DomainConflictException>(() => Configure(period, 0, ReportingFramework.Full));
        await Assert.ThrowsAsync<DomainValidationException>(() => Configure(period, 1, (ReportingFramework)999));

        foreach (var item in new[] { AccountingChecklist.Documents, AccountingChecklist.Bank, AccountingChecklist.Balances })
            await months.SetChecklistItemAsync(actor, client, period, item, true, default);
        await months.ReviewAsync(actor, client, period, default);
        await Assert.ThrowsAsync<DomainConflictException>(() => Save(2));
        await Assert.ThrowsAsync<DomainConflictException>(() => SaveMicro(1));
        Assert.Equal(2, (await Read()).Revision);
        await Assert.ThrowsAsync<DomainConflictException>(() => Configure(november, 1, ReportingFramework.Tg1001));
        await Assert.ThrowsAsync<DomainConflictException>(() => Configure(period, 1, ReportingFramework.Full));

        var january = period.AddMonths(1);
        await months.OpenAsync(actor, client, january, default);
        await Configure(january, 1, ReportingFramework.Full);
        await Configure(january, 2, ReportingFramework.Tg1000);
        var history = await Timeline();
        Assert.Equal(3, history.Changes.Count);
        Assert.Equal(january, history.NextAfter(november));
        Assert.Equal(ReportingFramework.Tg1002, history.At(period)?.Model);
        Assert.Equal(ReportingFramework.Tg1000, history.At(january)?.Model);

        await accounts.SetActiveAsync(actor, client, "5.01", true, default);
        await Configure(january, 3, ReportingFramework.Tg1001);
        var february = january.AddMonths(1);
        await months.OpenAsync(actor, client, february, default);
        foreach (var month in new[] { january, february })
        {
            await Record(month, Guid.NewGuid(), "1.01", "4.01", month == january ? 100m : 200m);
            await Record(month, Guid.NewGuid(), "5.01", "1.01", 100m);
            await Record(month, Guid.NewGuid(), "5.02", "1.01", 15m);
            var smallLines = new Dictionary<string, MicroLine>(lines) { ["5.02"] = MicroLine.IncomeTaxes };
            await months.SaveMicroMappingAsync(actor, client, month, 0, smallLines, ReportingFramework.Tg1001, default);
            var saved = await months.ReadMicroMappingAsync(actor, client, month, ReportingFramework.Tg1001, default);
            var monthly = AccountingPeriodResult.From(await months.ReadTrialBalanceAsync(actor, client, month, default));
            var small = MicroStatement.From(monthly, saved.Lines, ReportingFramework.Tg1001);
            Assert.Equal(month == january ? -15m : 85m, small.Rows.Last().Amount);
            Assert.Equal(month == january ? 0m : 100m, small.Rows.Single(row => row.Label == "Resultado antes dos tributos sobre o lucro").Amount);
            Assert.Empty(MicroStatement.From(monthly, saved.Lines, ReportingFramework.Tg1002).Rows);
        }
        var smallHtml = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(path.Replace("2026-12", "2027-02")));
        Assert.Contains("DRE mensal · Pequenas empresas", smallHtml);
        Assert.Contains("IRPJ e CSLL sobre o lucro", smallHtml);
        Assert.DoesNotContain("Sem comparação disponível", smallHtml);
        var smallPrintPath = path.Replace("2026-12", "2027-02") + "?handler=PrintSimplified&framework=Tg1001&revision=1";
        var smallPrint = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(smallPrintPath));
        Assert.Contains("NBC TG 1001", smallPrint);
        Assert.Contains("2027-01", smallPrint);
        Assert.Contains("85,00", smallPrint);
        Assert.Contains("-15,00", smallPrint);
        await Configure(february, 4, ReportingFramework.Tg1002);
        using var oldFrameworkPrint = await scenario.Colleague.GetAsync(smallPrintPath);
        Assert.Equal(HttpStatusCode.Conflict, oldFrameworkPrint.StatusCode);
        Assert.Equal(0, (await months.ReadMicroMappingAsync(actor, client, february, ReportingFramework.Tg1002, default)).Revision);
        Assert.Equal(1, (await months.ReadMicroMappingAsync(actor, client, february, ReportingFramework.Tg1001, default)).Revision);

        await Configure(february, 5, ReportingFramework.Tg1000);
        await Record(february, Guid.NewGuid(), "1.01", "4.02", 15m);
        var smeLines = new Dictionary<string, MicroLine>(lines)
        {
            ["5.02"] = MicroLine.IncomeTaxes,
            ["4.02"] = MicroLine.Discontinued
        };
        await months.SaveMicroMappingAsync(actor, client, february, 0, smeLines, ReportingFramework.Tg1000, default);
        var smeMapping = await months.ReadMicroMappingAsync(actor, client, february, ReportingFramework.Tg1000, default);
        var febResult = AccountingPeriodResult.From(await months.ReadTrialBalanceAsync(actor, client, february, default));
        var sme = MicroStatement.From(febResult, smeMapping.Lines, ReportingFramework.Tg1000);
        Assert.Equal(85m, sme.Rows.Single(row => row.Label == "Resultado líquido das operações continuadas").Amount);
        Assert.Equal(100m, sme.Rows.Last().Amount);
        Assert.Empty(MicroStatement.From(febResult, smeMapping.Lines, ReportingFramework.Tg1001).Rows);
        Assert.False(MicroStatement.Supports(ReportingFramework.Tg1002, MicroLine.General));
        var smeHtml = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(path.Replace("2026-12", "2027-02")));
        Assert.Contains("NBC TG 1000 (R1)", smeHtml);
        Assert.Contains("Sem comparação disponível", smeHtml);
        var smePrintPath = path.Replace("2026-12", "2027-02") + "?handler=PrintSimplified&framework=Tg1000&revision=1";
        var smePrint = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(smePrintPath));
        Assert.Contains("NBC TG 1000 (R1)", smePrint);
        Assert.Contains("Operações descontinuadas líquidas de tributos", smePrint);
        Assert.Contains("Sem mês anterior comparável", smePrint);
        Assert.Contains("100,00", smePrint);
        Assert.DoesNotContain("<form", smePrint);
        Assert.DoesNotContain("4.02", (await months.ReadMicroMappingAsync(actor, client, february,
            ReportingFramework.Tg1001, default)).Lines.Keys);

        var march = february.AddMonths(1);
        var april = march.AddMonths(1);
        await months.OpenAsync(actor, client, march, default);
        await Configure(march, 6, ReportingFramework.Full);
        await months.OpenAsync(actor, client, april, default);
        var printCategories = new Dictionary<string, ResultCategory>
        {
            ["4.01"] = ResultCategory.Operating,
            ["5.02"] = ResultCategory.Financing
        };
        foreach (var printMonth in new[] { march, april })
        {
            await Record(printMonth, Guid.NewGuid(), "1.01", "4.01", 200m);
            await Record(printMonth, Guid.NewGuid(), "5.02", "1.01", 15m);
            await months.SaveClassificationAsync(actor, client, printMonth, 0, printCategories, default);
        }
        var aprilPath = path.Replace("2026-12", "2027-04");
        var printPath = aprilPath + "?handler=Print&revision=1";
        var printHtml = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(printPath));
        Assert.Contains("Composição por conta", printHtml);
        Assert.Contains("2027-03", printHtml);
        Assert.Contains("185,00", printHtml);
        Assert.Contains("-15,00", printHtml);
        Assert.DoesNotContain("<form", printHtml);
        using var stalePrint = await scenario.Colleague.GetAsync(aprilPath + "?handler=Print&revision=2");
        Assert.Equal(HttpStatusCode.Conflict, stalePrint.StatusCode);
        await Record(april, Guid.NewGuid(), "1.01", "4.02", 1m);
        using var incompletePrint = await scenario.Colleague.GetAsync(printPath);
        Assert.Equal(HttpStatusCode.Conflict, incompletePrint.StatusCode);
        await Record(january, Guid.NewGuid(), "1.01", "4.02", 1m);
        using var incompleteSmallPrint = await scenario.Colleague.GetAsync(
            path.Replace("2026-12", "2027-01") + "?handler=PrintSimplified&framework=Tg1001&revision=1");
        Assert.Equal(HttpStatusCode.Conflict, incompleteSmallPrint.StatusCode);
    }

    [Fact]
    public async Task Accounting_position_includes_untransferred_result_without_counting_transfers_twice()
    {
        await using var scenario = await OfficeScenario.CreateAsync();
        await using var scope = scenario.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var months = services.GetRequiredService<IAccountingMonthService>();
        var accounts = services.GetRequiredService<IChartOfAccountsService>();
        var period = new DateOnly(2026, 12, 1);
        var actor = scenario.MemberId;
        var client = scenario.ClientId;

        await accounts.AddStarterAccountsAsync(actor, client, default);
        await accounts.CreateAsync(actor, client, "3.02", "Resultados acumulados", LedgerAccountGroup.Equity, default);
        foreach (var month in new[] { period.AddMonths(-1), period, period.AddMonths(1) })
            await months.OpenAsync(actor, client, month, default);

        Task Record(DateOnly month, string debit, string credit, decimal amount) =>
            months.RecordJournalEntryAsync(actor, client, month,
                new JournalEntryDraft(Guid.NewGuid(), month, "Movimento fictício", debit, credit, amount, null), default);
        Task<TrialBalanceOverview> ReadBalance() => months.ReadTrialBalanceAsync(actor, client, period, default);

        await Record(period.AddMonths(-1), "1.01", "3.01", 200m);
        await Record(period.AddMonths(-1), "1.01", "4.01", 100m);
        await Record(period, "5.02", "1.01", 40m);
        await Record(period, "1.04", "2.01", 80m);
        await Record(period.AddMonths(1), "1.01", "4.01", 600m);
        await accounts.SetActiveAsync(actor, client, "1.04", false, default);

        var before = AccountingPosition.From(await ReadBalance());
        Assert.Equal(340m, before.AssetTotal);
        Assert.Equal(80m, before.LiabilityTotal);
        Assert.Equal(200m, before.RecordedEquity);
        Assert.Equal(60m, before.UntransferredResult);
        Assert.Equal(260m, before.EquityTotal);
        Assert.Equal(0m, before.Difference);
        Assert.False(Assert.Single(before.Assets, account => account.Code == "1.04").IsActive);

        await Record(period, "4.01", "3.02", 100m);
        await Record(period, "3.02", "5.02", 40m);
        var after = AccountingPosition.From(await ReadBalance());
        Assert.Equal(260m, after.RecordedEquity);
        Assert.Equal(0m, after.UntransferredResult);
        Assert.Equal(340m, after.LiabilityAndEquityTotal);
        Assert.Equal(0m, after.Difference);

        var path = $"/clients/{client}/accounting-month/2026-12/position";
        var page = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(path));
        Assert.Contains("Posição patrimonial", page);
        Assert.Contains("3.02 · Resultados acumulados", page);
        Assert.Contains("conta=3.02", page);
        Assert.Contains("Inativa", page);
        Assert.DoesNotContain("1.02 · Bancos", page);
        Assert.Contains("Exportar posição (CSV)", page);

        using var downloaded = await scenario.Colleague.GetAsync(path + "?handler=Export");
        Assert.Equal(HttpStatusCode.OK, downloaded.StatusCode);
        Assert.Equal("text/csv", downloaded.Content.Headers.ContentType?.MediaType);
        Assert.Contains("2026-12.csv", downloaded.Content.Headers.ContentDisposition?.ToString() ?? "");
        var csv = Encoding.UTF8.GetString(await downloaded.Content.ReadAsByteArrayAsync());
        Assert.StartsWith("\uFEFF", csv);
        Assert.Contains("\"Conta\";\"Ativo\";\"1.04\";\"Estoques\";\"Inativa\";\"80,00\"", csv);
        Assert.Contains("\"Resumo\";\"\";\"\";\"Total do passivo e patrimônio líquido com resultado\";\"\";\"340,00\"", csv);
        Assert.Contains("\"Diferença em relação ao ativo\";\"\";\"0,00\"", csv);
        Assert.DoesNotContain("600,00", csv);

        using var unopened = await scenario.Colleague.GetAsync(path.Replace("2026-12", "2027-02") + "?handler=Export");
        Assert.Equal(HttpStatusCode.NotFound, unopened.StatusCode);
    }

    [Fact]
    public async Task Cash_movement_excludes_transfers_between_selected_accounts_from_inflows_and_outflows()
    {
        await using var scenario = await OfficeScenario.CreateAsync();
        await using var scope = scenario.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var months = services.GetRequiredService<IAccountingMonthService>();
        var accounts = services.GetRequiredService<IChartOfAccountsService>();
        var period = new DateOnly(2026, 12, 1);
        var actor = scenario.MemberId;
        var client = scenario.ClientId;

        await accounts.AddStarterAccountsAsync(actor, client, default);
        await months.OpenAsync(actor, client, period.AddMonths(-1), default);
        await months.OpenAsync(actor, client, period, default);

        Task Record(DateOnly month, Guid id, string description, string debit, string credit, decimal amount, int day = 1) =>
            months.RecordJournalEntryAsync(actor, client, month,
                new JournalEntryDraft(id, month.AddDays(day - 1), description, debit, credit, amount, null), default);

        await Record(period.AddMonths(-1), Guid.NewGuid(), "Venda anterior", "1.01", "4.01", 100m);
        await Record(period.AddMonths(-1), Guid.NewGuid(), "Repasse anterior", "1.02", "1.01", 20m);
        await Record(period, Guid.NewGuid(), "Venda recebida no banco", "1.02", "4.01", 120m);
        await Record(period, Guid.NewGuid(), "Despesa paga em caixa", "5.02", "1.01", 40m);
        await Record(period, Guid.NewGuid(), "Repasse entre banco e caixa", "1.01", "1.02", 60m, day: 2);
        await Record(period, Guid.NewGuid(), "Compra sem pagamento", "1.04", "2.01", 70m);
        var duplicate = Guid.NewGuid();
        await Record(period, duplicate, "Venda duplicada", "1.02", "4.01", 10m);
        await months.ReverseJournalEntryAsync(actor, client, period, duplicate, period.AddDays(2), "Estorno da venda", default);
        await accounts.SetActiveAsync(actor, client, "1.02", false, default);

        var journal = await months.ReadJournalAsync(actor, client, period, null, default);
        var trial = await months.ReadTrialBalanceAsync(actor, client, period, default);
        var together = CashMovementOverview.From(trial, journal.Entries, new HashSet<string> { "1.01", "1.02" });
        Assert.Equal(100m, together.OpeningBalance);
        Assert.Equal(130m, together.Inflows);
        Assert.Equal(50m, together.Outflows);
        Assert.Equal(60m, together.Transfers);
        Assert.Equal(180m, together.ClosingBalance);
        Assert.Equal(5, together.Entries.Count);
        Assert.Equal(190m, together.Entries[^2].BalanceAfter);
        Assert.Equal(CashMovementKind.Transfer, together.Entries[^2].Kind);
        Assert.Equal(together.ClosingBalance, together.Entries[^1].BalanceAfter);

        var cash = CashMovementOverview.From(trial, journal.Entries, new HashSet<string> { "1.01" });
        Assert.Equal(80m, cash.OpeningBalance);
        Assert.Equal(60m, cash.Inflows);
        Assert.Equal(40m, cash.Outflows);
        Assert.Equal(0m, cash.Transfers);
        Assert.Equal(100m, cash.ClosingBalance);
        Assert.Equal(new[] { 40m, 100m }, cash.Entries.Select(entry => entry.BalanceAfter).ToArray());

        var path = $"/clients/{client}/accounting-month/2026-12/cash-movement";
        var html = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(path + "?contas=1.01&contas=1.02"));
        Assert.Contains("Saldo após movimento", html);
        Assert.Contains("Transferência interna", html);
        Assert.Contains("Estorno da venda", html);
        Assert.Contains("180,00", html);
        Assert.Contains("Inativa", html);
        Assert.DoesNotContain("Compra sem pagamento", html);
        var invalid = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(path + "?contas=4.01"));
        Assert.Contains("Selecione apenas contas do ativo do cliente", invalid);
        Assert.DoesNotContain("Resumo das contas selecionadas", invalid);

        Assert.Contains("Exportar movimentação (CSV)", html);
        using var downloaded = await scenario.Colleague.GetAsync(path + "?handler=Export&contas=1.02&contas=1.01");
        Assert.Equal(HttpStatusCode.OK, downloaded.StatusCode);
        Assert.Equal("text/csv", downloaded.Content.Headers.ContentType?.MediaType);
        Assert.Contains("2026-12.csv", downloaded.Content.Headers.ContentDisposition?.ToString() ?? "");
        var csv = Encoding.UTF8.GetString(await downloaded.Content.ReadAsByteArrayAsync());
        Assert.StartsWith("\uFEFF", csv);
        Assert.Contains(";\"1.01, 1.02\";\"Resumo\";\"\";\"Saldo final\";\"\";\"\";\"\";\"180,00\"", csv);
        Assert.Contains(";\"Repasse entre banco e caixa\";\"Transferência interna\";\"1.01\";\"1.02\";\"60,00\";\"190,00\"", csv);
        Assert.DoesNotContain("Compra sem pagamento", csv);

        var singleCsv = await scenario.Colleague.GetStringAsync(path + "?handler=Export&contas=1.01");
        Assert.Contains(";\"Repasse entre banco e caixa\";\"Entrada\";\"1.01\";\"1.02\";\"60,00\";\"100,00\"", singleCsv);

        var dateRange = "&inicio=2026-12-03&fim=2026-12-03";
        var rangeHtml = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(path + "?contas=1.01&contas=1.02" + dateRange));
        Assert.Contains("03/12/2026 a 03/12/2026", rangeHtml);
        Assert.Contains("190,00", rangeHtml);
        Assert.Contains("180,00", rangeHtml);
        Assert.Contains("Estorno da venda", rangeHtml);
        Assert.DoesNotContain("Repasse entre banco e caixa", rangeHtml);

        var rangeCsv = await scenario.Colleague.GetStringAsync(path + "?handler=Export&contas=1.01&contas=1.02" + dateRange);
        Assert.Contains("\"2026-12\";\"03/12/2026\";\"03/12/2026\";", rangeCsv);
        Assert.Contains("\"Saldo de abertura\";\"\";\"\";\"\";\"190,00\"", rangeCsv);
        Assert.Contains("\"Estorno da venda\";\"Saída\";\"4.01\";\"1.02\";\"10,00\";\"180,00\"", rangeCsv);
        Assert.DoesNotContain("Repasse entre banco e caixa", rangeCsv);

        var token = ExtractAntiforgeryToken(await scenario.Colleague.GetStringAsync(path + "?contas=1.01&contas=1.02" + dateRange));
        Task<HttpResponseMessage> Compare(string balance, string action = "") =>
            scenario.Colleague.PostAsync(path + "?handler=Compare", new FormUrlEncodedContent(
            [
                new("__RequestVerificationToken", token),
                new("contas", "1.01"),
                new("contas", "1.02"),
                new("inicio", "2026-12-03"),
                new("fim", "2026-12-03"),
                new("saldoInformado", balance),
                new("acao", action),
            ]));

        using var matching = await Compare("180,00");
        Assert.Equal(HttpStatusCode.OK, matching.StatusCode);
        Assert.Contains("Os saldos coincidem.", WebUtility.HtmlDecode(await matching.Content.ReadAsStringAsync()));

        using var compared = await Compare("185,00", "exportar");
        Assert.Equal(HttpStatusCode.OK, compared.StatusCode);
        Assert.Equal("text/csv", compared.Content.Headers.ContentType?.MediaType);
        var comparisonCsv = Encoding.UTF8.GetString(await compared.Content.ReadAsByteArrayAsync());
        Assert.Contains("\"Conferência\";\"\";\"Saldo informado\";\"\";\"\";\"\";\"185,00\"", comparisonCsv);
        Assert.Contains("\"Diferença (contábil menos informado)\";\"\";\"\";\"\";\"-5,00\"", comparisonCsv);
        Assert.DoesNotContain("\"Conferência\"", rangeCsv);

        using var invalidBalance = await Compare("185,001", "exportar");
        Assert.Equal(HttpStatusCode.BadRequest, invalidBalance.StatusCode);

        using var invalidRange = await scenario.Colleague.GetAsync(path + "?handler=Export&contas=1.01&inicio=2026-12-04&fim=2026-12-03");
        Assert.Equal(HttpStatusCode.BadRequest, invalidRange.StatusCode);
        using var outsideMonth = await scenario.Colleague.GetAsync(path + "?handler=Export&contas=1.01&inicio=2026-11-30");
        Assert.Equal(HttpStatusCode.BadRequest, outsideMonth.StatusCode);

        using var invalidExport = await scenario.Colleague.GetAsync(path + "?handler=Export&contas=4.01");
        Assert.Equal(HttpStatusCode.BadRequest, invalidExport.StatusCode);
        using var noSelection = await scenario.Colleague.GetAsync(path + "?handler=Export");
        Assert.Equal(HttpStatusCode.BadRequest, noSelection.StatusCode);
        using var unopened = await scenario.Colleague.GetAsync(path.Replace("2026-12", "2027-01") + "?handler=Export&contas=1.01");
        Assert.Equal(HttpStatusCode.NotFound, unopened.StatusCode);
    }
}
