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

        Task<HttpResponseMessage> Post(HttpClient browser, string token, string handler, string value,
            string reference = "", string title = "", Guid? itemId = null) =>
            browser.PostAsync($"{path}?handler={handler}", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["period"] = value,
                ["reference"] = reference,
                ["title"] = title,
                ["itemId"] = itemId?.ToString() ?? "",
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
        Assert.Contains("Acompanhar fechamento", pending);
        Assert.Contains($"href=\"#payroll-month-{period}\"", pending);
        Assert.Contains("Falta registrar o processamento externo", pending);
        Assert.DoesNotContain("Pronta para fechar", pending);
        using var noProcessing = await Post(scenario.Colleague, colleagueToken, "Close", period);
        Assert.Equal(HttpStatusCode.OK, noProcessing.StatusCode);
        Assert.Contains("Registre o processamento externo antes de fechar",
            WebUtility.HtmlDecode(await noProcessing.Content.ReadAsStringAsync()));
        using var missingMonthItem = await Post(scenario.Colleague, colleagueToken, "AddItem", "2026-11",
            title: "Conferir apontamentos");
        Assert.Equal(HttpStatusCode.OK, missingMonthItem.StatusCode);
        Assert.Contains("Abra a competência antes de registrar pendências",
            WebUtility.HtmlDecode(await missingMonthItem.Content.ReadAsStringAsync()));

        const string itemTitle = "Conferir apontamentos";
        using var addedItem = await Post(scenario.Colleague, colleagueToken, "AddItem", period, title: itemTitle);
        Assert.Equal(HttpStatusCode.Redirect, addedItem.StatusCode);
        using var repeatedItem = await Post(scenario.Admin, adminToken, "AddItem", period, title: itemTitle);
        Assert.Equal(HttpStatusCode.Redirect, repeatedItem.StatusCode);
        var openItemPage = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(path));
        Assert.Contains("1 em aberto", openItemPage);
        Assert.Contains("1 pendência em aberto", openItemPage);
        Assert.Contains("Falta registrar o processamento externo", openItemPage);
        Assert.Contains(itemTitle, openItemPage);
        using var recorded = await Post(scenario.Colleague, colleagueToken, "RecordProcessing", period, "FOLHA-1226");
        Assert.Equal(HttpStatusCode.Redirect, recorded.StatusCode);
        using var openItems = await Post(scenario.Colleague, colleagueToken, "Close", period);
        Assert.Equal(HttpStatusCode.OK, openItems.StatusCode);
        Assert.Contains("Resolva as pendências antes de fechar",
            WebUtility.HtmlDecode(await openItems.Content.ReadAsStringAsync()));
        using var repeated = await Post(scenario.Admin, adminToken, "RecordProcessing", period, "FOLHA-1226");
        Assert.Equal(HttpStatusCode.Redirect, repeated.StatusCode);
        using var conflict = await Post(scenario.Admin, adminToken, "RecordProcessing", period, "OUTRA-REFERENCIA");
        Assert.Equal(HttpStatusCode.OK, conflict.StatusCode);
        Assert.Contains("outra referência", WebUtility.HtmlDecode(await conflict.Content.ReadAsStringAsync()));

        await using var scope = scenario.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var item = await db.Set<PayrollMonthItem>().AsNoTracking().SingleAsync(row => row.ClientId == scenario.ClientId);
        Assert.Equal(scenario.MemberId, item.OpenedById);
        Assert.Null(item.ResolvedAt);
        using var wrongMonth = await Post(scenario.Admin, adminToken, "ResolveItem", "2026-11", itemId: item.Id);
        Assert.Equal(HttpStatusCode.OK, wrongMonth.StatusCode);
        using var resolved = await Post(scenario.Admin, adminToken, "ResolveItem", period, itemId: item.Id);
        Assert.Equal(HttpStatusCode.Redirect, resolved.StatusCode);
        using var repeatedResolution = await Post(scenario.Colleague, colleagueToken, "ResolveItem", period, itemId: item.Id);
        Assert.Equal(HttpStatusCode.Redirect, repeatedResolution.StatusCode);
        var resolvedItem = await db.Set<PayrollMonthItem>().AsNoTracking().SingleAsync(row => row.Id == item.Id);
        Assert.Equal(scenario.AdminId, resolvedItem.ResolvedById);
        Assert.NotNull(resolvedItem.ResolvedAt);
        var month = await db.Set<PayrollMonth>().AsNoTracking().SingleAsync(row => row.ClientId == scenario.ClientId);
        Assert.Equal(new DateOnly(2026, 12, 1), month.Period);
        Assert.Equal(scenario.MemberId, month.ProcessedById);
        Assert.NotNull(month.ProcessedAt);
        Assert.Equal("FOLHA-1226", month.ExternalReference);
        var processed = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(path));
        Assert.Contains("Processamento externo registrado", processed);
        Assert.Contains("Pronta para fechar", processed);
        Assert.Contains("Fechar competência", processed);
        Assert.Contains("FOLHA-1226", processed);
        Assert.Contains("0 em aberto", processed);
        Assert.Contains("Resolvida em", processed);
        Assert.Contains(itemTitle, processed);
        Assert.DoesNotContain("OUTRA-REFERENCIA", processed);

        var documentsPath = $"/clients/{scenario.ClientId}/documents";
        var docsToken = ExtractAntiforgeryToken(await scenario.Colleague.GetStringAsync(documentsPath));
        const string documentTitle = "Guia fictícia da folha";
        using var upload = new MultipartFormDataContent();
        upload.Add(new StringContent(documentTitle), "Upload.Title");
        upload.Add(new StringContent("Payroll"), "Upload.Category");
        upload.Add(new StringContent("2026-12-20"), "Upload.Competence");
        upload.Add(new StringContent(docsToken), "__RequestVerificationToken");
        var pdf = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes("%PDF-1.7\nGuia de teste\n%%EOF"));
        pdf.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
        upload.Add(pdf, "Upload.File", "guia.pdf");
        using var uploaded = await scenario.Colleague.PostAsync($"{documentsPath}?handler=UnifiedUpload", upload);
        Assert.Equal(HttpStatusCode.Redirect, uploaded.StatusCode);
        var documentId = await db.ClientDocuments.Where(document => document.ClientId == scenario.ClientId
            && document.Title == documentTitle).Select(document => document.Id).SingleAsync();
        var versionId = await db.ClientDocumentVersions.Where(version => version.DocumentId == documentId)
            .Select(version => version.Id).SingleAsync();

        Task<HttpResponseMessage> Link(string monthKey, string kind) => scenario.Colleague.PostAsync(
            $"{path}?handler=LinkDocument", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["period"] = monthKey,
                ["kind"] = kind,
                ["versionId"] = versionId.ToString(),
                ["__RequestVerificationToken"] = colleagueToken,
            }));
        using var otherMonth = await Post(scenario.Admin, adminToken, "Open", "2026-11");
        Assert.Equal(HttpStatusCode.Redirect, otherMonth.StatusCode);
        using var rejectedLink = await Link("2026-11", "Guide");
        Assert.Equal(HttpStatusCode.OK, rejectedLink.StatusCode);
        Assert.Contains("deste cliente e mês", WebUtility.HtmlDecode(await rejectedLink.Content.ReadAsStringAsync()));
        using var linked = await Link(period, "Guide");
        Assert.Equal(HttpStatusCode.Redirect, linked.StatusCode);
        using var repeatedLink = await Link(period, "Guide");
        Assert.Equal(HttpStatusCode.Redirect, repeatedLink.StatusCode);
        using var conflictingLink = await Link(period, "Receipt");
        Assert.Equal(HttpStatusCode.OK, conflictingLink.StatusCode);
        Assert.Contains("outro tipo", WebUtility.HtmlDecode(await conflictingLink.Content.ReadAsStringAsync()));
        var link = await db.Set<PayrollMonthDocument>().AsNoTracking().SingleAsync();
        Assert.Equal(PayrollMonthDocumentKind.Guide, link.Kind);
        Assert.Equal(versionId, link.VersionId);
        Assert.Equal(scenario.MemberId, link.LinkedById);
        var documentPage = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(path));
        Assert.Contains(documentTitle, documentPage);
        Assert.Contains($"versionId={versionId}", documentPage);

        using var unlinked = await scenario.Admin.PostAsync($"{path}?handler=UnlinkDocument",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["period"] = period,
                ["linkId"] = link.Id.ToString(),
                ["__RequestVerificationToken"] = adminToken,
            }));
        Assert.Equal(HttpStatusCode.Redirect, unlinked.StatusCode);
        var removedLink = await db.Set<PayrollMonthDocument>().AsNoTracking().SingleAsync();
        Assert.NotNull(removedLink.RemovedAt);
        Assert.Equal(scenario.AdminId, removedLink.RemovedById);
        Assert.True(await db.ClientDocumentVersions.AnyAsync(version => version.Id == versionId));

        using var relinked = await Link(period, "Guide");
        Assert.Equal(HttpStatusCode.Redirect, relinked.StatusCode);
        using var closed = await Post(scenario.Admin, adminToken, "Close", period);
        Assert.Equal(HttpStatusCode.Redirect, closed.StatusCode);
        Assert.Equal($"{path}#payroll-month-{period}", closed.Headers.Location?.OriginalString);
        using var repeatClose = await Post(scenario.Colleague, colleagueToken, "Close", period);
        Assert.Equal(HttpStatusCode.Redirect, repeatClose.StatusCode);
        using var closedItem = await Post(scenario.Colleague, colleagueToken, "AddItem", period, title: "Novo item");
        Assert.Equal(HttpStatusCode.OK, closedItem.StatusCode);
        Assert.Contains("competência está fechada", WebUtility.HtmlDecode(await closedItem.Content.ReadAsStringAsync()));
        using var closedLink = await Link(period, "Guide");
        Assert.Equal(HttpStatusCode.OK, closedLink.StatusCode);
        var closedMonth = await db.Set<PayrollMonth>().AsNoTracking().SingleAsync(row => row.ClientId == scenario.ClientId
            && row.Period == new DateOnly(2026, 12, 1));
        Assert.NotNull(closedMonth.ClosedAt);
        Assert.Equal(scenario.AdminId, closedMonth.ClosedById);
        Assert.Equal(1, await db.Set<PayrollMonthDocument>().CountAsync(row => row.RemovedAt == null));
        var closedPage = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(path));
        Assert.Contains("Fechada em", closedPage);
        Assert.DoesNotContain($"href=\"#payroll-month-{period}\"", closedPage);
        Assert.Contains("href=\"#payroll-month-2026-11\"", closedPage);
        Assert.Contains(documentTitle, closedPage);

        using var processedOther = await Post(scenario.Admin, adminToken, "RecordProcessing", "2026-11");
        Assert.Equal(HttpStatusCode.Redirect, processedOther.StatusCode);
        var competing = await Task.WhenAll(
            Post(scenario.Admin, adminToken, "Close", "2026-11"),
            Post(scenario.Colleague, colleagueToken, "AddItem", "2026-11", title: "Pendência concorrente"));
        Assert.Single(competing, response => response.StatusCode == HttpStatusCode.Redirect);
        foreach (var response in competing)
        {
            using (response)
            {
                Assert.Contains(response.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Redirect });
            }
        }
        var other = await db.Set<PayrollMonth>().AsNoTracking().SingleAsync(row => row.ClientId == scenario.ClientId
            && row.Period == new DateOnly(2026, 11, 1));
        Assert.Equal(other.ClosedAt is null, await db.Set<PayrollMonthItem>().AnyAsync(row => row.ClientId == scenario.ClientId
            && row.Period == other.Period && row.ResolvedAt == null));

        using var portal = await AppointmentPortalBrowserAsync(scenario.Factory, scenario.ClientId, scenario.ContactId);
        using var denied = await portal.GetAsync(path);
        Assert.Contains(denied.StatusCode,
            new[] { HttpStatusCode.Redirect, HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden });
    }
}
