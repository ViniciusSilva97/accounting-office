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
        Assert.Contains(itemTitle, openItemPage);
        using var recorded = await Post(scenario.Colleague, colleagueToken, "RecordProcessing", period, "FOLHA-1226");
        Assert.Equal(HttpStatusCode.Redirect, recorded.StatusCode);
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

        using var portal = await AppointmentPortalBrowserAsync(scenario.Factory, scenario.ClientId, scenario.ContactId);
        using var denied = await portal.GetAsync(path);
        Assert.Contains(denied.StatusCode,
            new[] { HttpStatusCode.Redirect, HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden });
    }
}
