using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    private static async Task VerifyFiscalRoutine(AccountingOfficeApiFactory factory, HttpClient admin,
        HttpClient colleague, Guid clientId, Guid adminId, Guid memberId)
    {
        const string period = "2026-11";
        var path = $"/clients/{clientId}/fiscal-routine";
        var page = path + "?competencia=" + period;
        Assert.Contains("Abrir rotina fiscal", await admin.GetStringAsync($"/clients/{clientId}"));
        Assert.Contains("Nenhuma rotina iniciada", await admin.GetStringAsync(path));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync(path + "?competencia=2026-13")).StatusCode);

        var adminToken = ExtractAntiforgeryToken(await admin.GetStringAsync(page));
        var colleagueToken = ExtractAntiforgeryToken(await colleague.GetStringAsync(page));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(path + "?handler=Start",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["competencia"] = period }))).StatusCode);

        Task<HttpResponseMessage> Start(HttpClient browser, string token, string month = period) =>
            PostFiscalRoutine(browser, path, "Start", token, month);

        Task<HttpResponseMessage> Complete(HttpClient browser, string token, string? step) =>
            PostFiscalRoutine(browser, path, "Complete", token, period, step);

        Assert.All(await Task.WhenAll(Start(admin, adminToken), Start(colleague, colleagueToken)),
            response => Assert.Equal(HttpStatusCode.Redirect, response.StatusCode));
        Assert.Contains("0 de 3 etapas concluídas", await admin.GetStringAsync(page));
        Task<HttpResponseMessage> Plan(Guid assigneeId, string dueDate) =>
            admin.PostAsync(path + "?handler=Plan", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = adminToken,
                ["competencia"] = period,
                ["assigneeId"] = assigneeId.ToString(),
                ["dueDate"] = dueDate,
            }));

        Assert.Equal(HttpStatusCode.BadRequest, (await Plan(Guid.NewGuid(), "2000-01-01")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Plan(memberId, "2000-02-30")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Plan(memberId, "2000-01-01")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Plan(memberId, "2000-01-01")).StatusCode);
        var planned = await admin.GetStringAsync(page);
        Assert.Contains("Em atraso", planned);
        Assert.Contains("01/01/2000", planned);

        var registration = await admin.PostAsJsonAsync("/api/v1/clients", new
        {
            EntityType = "Company", TaxId = "98.765.432/0002-99", LegalName = "Outra empresa fiscal",
            TradeName = "Outra empresa", ServiceScope = "Mixed", StartOfService = "2026-11-01",
        });
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        using var registrationJson = JsonDocument.Parse(await registration.Content.ReadAsStringAsync());
        var otherClientId = registrationJson.RootElement.GetProperty("id").GetGuid();

        Guid documentId;
        await using (var seedScope = factory.Services.CreateAsyncScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var officeId = await seedDb.Clients.Where(client => client.Id == clientId).Select(client => client.OfficeId).SingleAsync();
            ClientDocument CreateDocument(Guid owner, string title, ClientDocumentCategory category, DateOnly? competence) =>
                ClientDocument.Create(officeId, owner, ClientDocumentActorKind.OfficeMember, adminId, title, category, competence,
                    new StoredClientDocumentData(Guid.NewGuid().ToString("N"), "fiscal.pdf", "application/pdf", 42, new string('a', 64)),
                    DateTimeOffset.UtcNow);

            var selectedDocument = CreateDocument(clientId, "Fiscal do mês", ClientDocumentCategory.Fiscal, new DateOnly(2026, 11, 14));
            documentId = selectedDocument.Id;
            seedDb.ClientDocuments.AddRange(
                selectedDocument,
                CreateDocument(clientId, "Fiscal do próximo mês", ClientDocumentCategory.Fiscal, new DateOnly(2026, 12, 1)),
                CreateDocument(clientId, "Documento contábil", ClientDocumentCategory.Accounting, new DateOnly(2026, 11, 1)),
                CreateDocument(clientId, "Fiscal sem competência", ClientDocumentCategory.Fiscal, null),
                CreateDocument(otherClientId, "Fiscal de outra empresa", ClientDocumentCategory.Fiscal, new DateOnly(2026, 11, 1)));
            await seedDb.SaveChangesAsync();
        }

        var fiscalDocumentsPage = await colleague.GetStringAsync(page);
        Assert.Contains($"#document-{documentId}", fiscalDocumentsPage);
        Assert.DoesNotContain("Fiscal do próximo mês", WebUtility.HtmlDecode(fiscalDocumentsPage));
        Assert.DoesNotContain("Documento contábil", WebUtility.HtmlDecode(fiscalDocumentsPage));
        Assert.DoesNotContain("Fiscal sem competência", WebUtility.HtmlDecode(fiscalDocumentsPage));
        Assert.DoesNotContain("Fiscal de outra empresa", fiscalDocumentsPage);
        Assert.Contains($"id=\"document-{documentId}\"", await colleague.GetStringAsync($"/clients/{clientId}/documents"));

        Assert.Equal(HttpStatusCode.BadRequest, (await Complete(admin, adminToken, null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Complete(admin, adminToken, "Inválida")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await Complete(admin, adminToken, nameof(FiscalRoutineStep.ReleaseForExternalProcessing))).StatusCode);

        Assert.All(await Task.WhenAll(
            Complete(admin, adminToken, nameof(FiscalRoutineStep.ReviewDocuments)),
            Complete(colleague, colleagueToken, nameof(FiscalRoutineStep.ReviewDocuments))),
            response => Assert.Equal(HttpStatusCode.Redirect, response.StatusCode));
        Task<HttpResponseMessage> Pending(HttpClient browser, string token, string handler, Guid itemId,
            string month = period, string title = "Conferir nota fiscal faltante") =>
            browser.PostAsync(path + "?handler=" + handler, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["competencia"] = month,
                ["itemId"] = itemId.ToString(),
                ["title"] = title,
            }));

        var firstPending = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.BadRequest,
            (await Pending(admin, adminToken, "OpenPending", firstPending, title: "   ")).StatusCode);
        Assert.All(await Task.WhenAll(
            Pending(admin, adminToken, "OpenPending", firstPending),
            Pending(colleague, colleagueToken, "OpenPending", firstPending)),
            response => Assert.Equal(HttpStatusCode.Redirect, response.StatusCode));
        Assert.Equal(HttpStatusCode.Conflict,
            (await Pending(admin, adminToken, "OpenPending", firstPending, title: "Título diferente")).StatusCode);
        var withPending = WebUtility.HtmlDecode(await admin.GetStringAsync(page));
        Assert.Contains("Em aberto: 1", withPending);
        Assert.Contains("Aguardando resolução das pendências", withPending);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await Complete(colleague, colleagueToken, nameof(FiscalRoutineStep.ResolvePendingItems))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Start(admin, adminToken, "2026-12")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await Pending(admin, adminToken, "ResolvePending", firstPending, "2026-12")).StatusCode);
        Assert.All(await Task.WhenAll(
            Pending(admin, adminToken, "ResolvePending", firstPending),
            Pending(colleague, colleagueToken, "ResolvePending", firstPending)),
            response => Assert.Equal(HttpStatusCode.Redirect, response.StatusCode));

        Assert.Equal(HttpStatusCode.Redirect,
            (await Complete(colleague, colleagueToken, nameof(FiscalRoutineStep.ResolvePendingItems))).StatusCode);
        var latePending = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Redirect, (await Pending(admin, adminToken, "OpenPending", latePending)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await Complete(admin, adminToken, nameof(FiscalRoutineStep.ReleaseForExternalProcessing))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect,
            (await Pending(colleague, colleagueToken, "ResolvePending", latePending)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect,
            (await Complete(admin, adminToken, nameof(FiscalRoutineStep.ReleaseForExternalProcessing))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await Pending(admin, adminToken, "OpenPending", Guid.NewGuid())).StatusCode);
        var completed = await admin.GetStringAsync(page);
        Assert.Contains("3 de 3 etapas concluídas", completed);
        Assert.DoesNotContain("Em atraso", completed);

        Assert.Equal(HttpStatusCode.Redirect, (await Start(admin, adminToken, "2026-12")).StatusCode);
        Assert.Contains("0 de 3 etapas concluídas", await admin.GetStringAsync(path + "?competencia=2026-12"));
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var routine = await db.Set<FiscalRoutine>().SingleAsync(row => row.ClientId == clientId && row.Period == new DateOnly(2026, 11, 1));
        Assert.Equal(3, routine.CompletedSteps);
        Assert.Equal(1, routine.WorkflowVersion);
        Assert.Equal(3, routine.TotalSteps);
        Assert.Equal(new[] { FiscalRoutineStep.ReviewDocuments, FiscalRoutineStep.ResolvePendingItems,
            FiscalRoutineStep.ReleaseForExternalProcessing }, routine.Steps);
        Assert.True(routine.IsComplete);
        Assert.Equal(memberId, routine.AssigneeId);
        Assert.Equal(new DateOnly(2000, 1, 1), routine.DueDate);
        var audit = await db.AuditEvents.Where(row => row.ObjectId == routine.Id).ToListAsync();
        Assert.Single(audit, row => row.Action == "fiscal_routine.started");
        Assert.Single(audit, row => row.Action == "fiscal_routine.planned" && row.ActorId == adminId);
        Assert.Equal(3, audit.Count(row => row.Action == "fiscal_routine.step_completed"));
        Assert.Equal(2, audit.Count(row => row.Action == "fiscal_routine.pending_opened"));
        Assert.Equal(2, audit.Count(row => row.Action == "fiscal_routine.pending_resolved"));
        var pending = await db.Set<FiscalPendingItem>().Where(item => item.RoutineId == routine.Id).ToListAsync();
        Assert.Equal(2, pending.Count);
        Assert.All(pending, item => Assert.NotNull(item.ResolvedAt));
        Assert.Contains(audit, row => row.ActorId == memberId && row.MetadataJson.Contains(nameof(FiscalRoutineStep.ResolvePendingItems), StringComparison.Ordinal));
        Assert.Contains(audit, row => row.ActorId == adminId && row.MetadataJson.Contains(nameof(FiscalRoutineStep.ReleaseForExternalProcessing), StringComparison.Ordinal));
    }

    private static Task<HttpResponseMessage> PostFiscalRoutine(HttpClient browser, string path, string handler,
        string token, string month, string? step = null)
    {
        var fields = new Dictionary<string, string>
        {
            ["competencia"] = month,
            ["__RequestVerificationToken"] = token,
        };
        if (step is not null)
            fields["step"] = step;

        return browser.PostAsync(path + "?handler=" + handler, new FormUrlEncodedContent(fields));
    }
}
