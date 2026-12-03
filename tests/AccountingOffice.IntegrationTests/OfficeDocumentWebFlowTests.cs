using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Office_document_forms_preserve_originals_require_review_and_isolate_downloads()
    {
        using var files = new TemporaryDocumentFiles();
        await using var rootFactory = new AccountingOfficeApiFactory();
        await using var factory = rootFactory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration(configuration =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["DocumentStorage:RootPath"] = files.Root,
                ["BusinessFileStorage:RootPath"] = Path.Combine(files.Root, "business-files"),
            })));
        await TestDatabase.ResetAsync(factory.Services);
        using var admin = Browser(factory);
        using var anonymous = Browser(factory);
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/v1/setup", new
        {
            LegalName = "Escritório de teste web", TaxId = "00.000.000/0001-00", OfficeEmail = "office@example.com",
            AdminEmail = "admin@example.com", AdminName = "Administrador", AdminPassword = "Admin#2026",
        })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Login(admin, "admin@example.com", "Admin#2026")).StatusCode);
        async Task<Guid> Register(string taxId, string name)
        {
            var response = await admin.PostAsJsonAsync("/api/v1/clients", new
            {
                EntityType = "Company", TaxId = taxId, LegalName = name, ServiceScope = "Mixed", StartOfService = "2026-11-01",
            });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return json.RootElement.GetProperty("id").GetGuid();
        }
        var clientId = await Register("12.345.678/0001-95", "Cliente web");
        var otherId = await Register("98.765.432/0001-99", "Outra carteira web");
        var path = $"/clients/{clientId}/documents";
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync(path)).StatusCode);
        var token = ExtractAntiforgeryToken(await admin.GetStringAsync(path));
        async Task<HttpResponseMessage> Upload(string handler, string field, byte[]? bytes, Guid? documentId = null, bool antiforgery = true)
        {
            using var form = new MultipartFormDataContent();
            if (antiforgery) form.Add(new StringContent(token), "__RequestVerificationToken");
            form.Add(new StringContent("Documento web fictício"), "Upload.Title");
            form.Add(new StringContent("Fiscal"), "Upload.Category");
            form.Add(new StringContent("2026-11-01"), "Upload.Competence");
            if (documentId.HasValue) form.Add(new StringContent(documentId.Value.ToString()), "documentId");
            if (bytes is not null)
            {
                var file = new ByteArrayContent(bytes);
                file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
                form.Add(file, field, "ficticio.pdf");
            }
            return await admin.PostAsync(path + "?handler=" + handler, form);
        }
        var original = Encoding.UTF8.GetBytes("%PDF-1.7\nDocumento original fictício\n%%EOF");
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload("UnifiedUpload", "Upload.File", original, antiforgery: false)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Upload("UnifiedUpload", "Upload.File", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Upload("UnifiedUpload", "Upload.File", Encoding.UTF8.GetBytes("arquivo inválido"))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Upload("UnifiedUpload", "Upload.File", original)).StatusCode);
        Guid documentId;
        Guid originalId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var document = await db.ClientDocuments.Include(row => row.Versions).SingleAsync(row => row.ClientId == clientId);
            documentId = document.Id;
            originalId = document.Versions.Single().Id;
            // O envio do escritório já é entregue; uma nova versão exige nova conferência.
            Assert.Equal(ClientDocumentStatus.Delivered, document.Status);
        }
        Task<HttpResponseMessage> Post(string handler, string? title = "Documento classificado") => admin.PostAsync(path + "?handler=" + handler,
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token,
                ["documentId"] = documentId.ToString(), ["title"] = title ?? "", ["category"] = "Fiscal", ["competence"] = "2026-11-01" }));
        Assert.Equal(HttpStatusCode.OK, (await Post("Deliver")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post("CompleteReview")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post("Classify", "")).StatusCode);
        var classification = await Post("Classify");
        Assert.Equal(HttpStatusCode.Redirect, classification.StatusCode);
        var documentAnchor = $"#document-{documentId}";
        Assert.EndsWith(documentAnchor, classification.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await Post("CompleteReview")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post("Deliver")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Upload("Version", "file", null, documentId)).StatusCode);
        var next = Encoding.UTF8.GetBytes("%PDF-1.7\nVersão nova fictícia\n%%EOF");
        var uploadedVersion = await Upload("Version", "file", next, documentId);
        Assert.Equal(HttpStatusCode.Redirect, uploadedVersion.StatusCode);
        Assert.EndsWith(documentAnchor, uploadedVersion.Headers.Location?.OriginalString);
        var dashboard = WebUtility.HtmlDecode(await admin.GetStringAsync("/dashboard"));
        Assert.Contains(documentAnchor, dashboard);
        Assert.Contains("Concluir análise", dashboard);
        Guid latestId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var document = await db.ClientDocuments.Include(row => row.Versions).SingleAsync(row => row.Id == documentId);
            Assert.Equal(ClientDocumentStatus.UnderReview, document.Status);
            Assert.Equal(2, document.Versions.Count);
            Assert.Equal(originalId, document.DeliveredVersionId);
            latestId = document.Versions.Single(row => row.Number == 2).Id;
        }
        async Task<byte[]> Download(Guid owner, Guid version)
        {
            var response = await admin.GetAsync($"/clients/{owner}/documents?handler=Download&documentId={documentId}&versionId={version}");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return await response.Content.ReadAsByteArrayAsync();
        }
        Assert.Equal(original, await Download(clientId, originalId));
        Assert.Equal(next, await Download(clientId, latestId));
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync($"/clients/{otherId}/documents?handler=Download&documentId={documentId}&versionId={originalId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post("Deliver")).StatusCode);
        var review = await Post("CompleteReview");
        Assert.Equal(HttpStatusCode.Redirect, review.StatusCode);
        Assert.EndsWith(documentAnchor, review.Headers.Location?.OriginalString);
        dashboard = WebUtility.HtmlDecode(await admin.GetStringAsync("/dashboard"));
        Assert.Contains(documentAnchor, dashboard);
        Assert.Contains("Entregar ao cliente", dashboard);

        var delivery = await Post("Deliver");
        Assert.Equal(HttpStatusCode.Redirect, delivery.StatusCode);
        Assert.EndsWith(documentAnchor, delivery.Headers.Location?.OriginalString);
        dashboard = await admin.GetStringAsync("/dashboard");
        Assert.DoesNotContain(documentAnchor, dashboard);
    }

    private sealed class TemporaryDocumentFiles : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "accounting-documents-" + Guid.NewGuid().ToString("N"));
        public void Dispose() { if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true); }
    }
}
