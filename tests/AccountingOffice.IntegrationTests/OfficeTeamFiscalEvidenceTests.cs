using System.Net;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Fiscal_evidence_is_independent()
    {
        await using var s = await OfficeScenario.CreateAsync();
        await VerifyFiscalEvidence(s.Factory, s.Admin, s.Colleague, s.ClientId, s.AdminId);
    }

    private static async Task VerifyFiscalEvidence(AccountingOfficeApiFactory factory, HttpClient admin,
        HttpClient colleague, Guid clientId, Guid adminId)
    {
        const string month = "2041-02";
        const string title = "Fiscal <script>evidencia</script>";
        var period = new DateOnly(2041, 2, 1);
        var routinePath = $"/clients/{clientId}/fiscal-routine";
        var path = routinePath + "/evidence";
        var page = path + "?competencia=" + month;
        using var anonymous = Browser(factory);
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync(page)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync(path + "?competencia=2041-13")).StatusCode);
        Assert.Contains("Inicie a rotina", await admin.GetStringAsync(page));
        Guid documentId;
        Guid versionId;
        Guid newerVersionId;
        Guid routineId;
        Guid otherClientId;
        Guid[] invalidVersions;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            await scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>().StartAsync(adminId, clientId, period, default);
            await scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>().StartAsync(adminId, clientId, period.AddMonths(1), default);
            var client = await db.Clients.SingleAsync(row => row.Id == clientId);
            routineId = await db.Set<FiscalRoutine>().Where(row => row.ClientId == clientId && row.Period == period).Select(row => row.Id).SingleAsync();
            otherClientId = await db.Clients.Where(row => row.LegalName == "Outra empresa fiscal").Select(row => row.Id).SingleAsync();
            var foreign = await db.Clients.FirstAsync(row => row.OfficeId != client.OfficeId);
            ClientDocument Create(Guid office, Guid owner, string name, ClientDocumentCategory category, DateOnly? competence)
            {
                var document = ClientDocument.Create(office, owner, ClientDocumentActorKind.OfficeMember, adminId,
                    name, category, competence, EvidenceFile(), DateTimeOffset.UtcNow);
                db.ClientDocuments.Add(document);
                return document;
            }
            var selected = Create(client.OfficeId, clientId, title, ClientDocumentCategory.Fiscal, period);
            documentId = selected.Id;
            versionId = selected.Versions.Single().Id;
            invalidVersions = new[]
            {
                Create(client.OfficeId, clientId, "Outro mês", ClientDocumentCategory.Fiscal, period.AddMonths(1)),
                Create(client.OfficeId, clientId, "Contábil", ClientDocumentCategory.Accounting, period),
                Create(client.OfficeId, clientId, "Sem competência", ClientDocumentCategory.Fiscal, null),
                Create(client.OfficeId, otherClientId, "Outro cliente", ClientDocumentCategory.Fiscal, period),
                Create(foreign.OfficeId, foreign.Id, "Outro escritório", ClientDocumentCategory.Fiscal, period),
            }.Select(document => document.Versions.Single().Id).ToArray();
            await db.SaveChangesAsync();
        }
        Assert.Contains(path, await admin.GetStringAsync(routinePath + "?competencia=" + month));
        var response = await admin.GetAsync(page);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var html = await response.Content.ReadAsStringAsync();
        var token = ExtractAntiforgeryToken(html);
        var colleagueToken = ExtractAntiforgeryToken(await colleague.GetStringAsync(page));
        Assert.DoesNotContain("<script>evidencia</script>", html);
        Assert.Contains(title, WebUtility.HtmlDecode(html));
        Assert.Contains(versionId.ToString(), html);
        Assert.All(invalidVersions, id => Assert.DoesNotContain(id.ToString(), html));
        Assert.Equal(HttpStatusCode.Forbidden, (await colleague.GetAsync($"/clients/{otherClientId}/fiscal-routine/evidence?competencia=" + month)).StatusCode);
        var evidenceId = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await PostFiscalEvidence(admin, path, "Record", "", month, evidenceId, versionId)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostFiscalEvidence(admin, path, "Record", token, month, Guid.Empty, versionId)).StatusCode);
        foreach (var invalid in invalidVersions.Append(Guid.NewGuid()))
            Assert.Equal(HttpStatusCode.BadRequest, (await PostFiscalEvidence(admin, path, "Record", token, month, Guid.NewGuid(), invalid)).StatusCode);

        // O formulário foi aberto na versão 1; uma versão nova não troca a escolha observada.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var documents = scope.ServiceProvider.GetRequiredService<IClientDocumentRepository>();
            var document = (await documents.GetAsync(documentId, default))!;
            document.AddOfficeVersion(await db.TeamMembers.SingleAsync(row => row.Id == adminId), EvidenceFile(), DateTimeOffset.UtcNow);
            documents.AddVersion(document.Versions.OrderByDescending(row => row.Number).First());
            documents.AddActivity(document.Activities.Last());
            await db.SaveChangesAsync();
            newerVersionId = document.Versions.OrderByDescending(row => row.Number).First().Id;
        }
        Assert.Equal(HttpStatusCode.Redirect, (await PostFiscalEvidence(admin, path, "Record", token, month, evidenceId, versionId)).StatusCode);
        Assert.All(await Task.WhenAll(PostFiscalEvidence(admin, path, "Record", token, month, evidenceId, versionId),
            PostFiscalEvidence(colleague, path, "Record", colleagueToken, month, Guid.NewGuid(), versionId)),
            result => Assert.Equal(HttpStatusCode.Redirect, result.StatusCode));
        Assert.Equal(HttpStatusCode.Conflict, (await PostFiscalEvidence(admin, path, "Record", token, month, evidenceId, newerVersionId)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PostFiscalEvidence(colleague, path, "Record", colleagueToken, month, evidenceId, versionId)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PostFiscalEvidence(admin, path, "Record", token, "2041-03", evidenceId, versionId)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var item = await db.Set<FiscalRoutineEvidence>().SingleAsync(row => row.RoutineId == routineId);
            Assert.Equal(versionId, item.VersionId);
            Assert.Equal(adminId, item.RecordedById);
            Assert.Equal(1, await db.AuditEvents.CountAsync(row => row.ObjectId == routineId && row.Action == "fiscal_routine.evidence_recorded"));
            var documents = scope.ServiceProvider.GetRequiredService<IClientDocumentRepository>();
            var document = (await documents.GetAsync(documentId, default))!;
            document.Classify(await db.TeamMembers.SingleAsync(row => row.Id == adminId), title,
                ClientDocumentCategory.Accounting, period.AddMonths(1), DateTimeOffset.UtcNow);
            documents.AddActivity(document.Activities.Last());
            await db.SaveChangesAsync();
        }
        html = await admin.GetStringAsync(page);
        Assert.Contains("versionId=" + versionId, html);
        Assert.Contains("classificação atual", WebUtility.HtmlDecode(html));
        Assert.Equal(HttpStatusCode.Redirect, (await PostFiscalEvidence(admin, path, "Record", token, month, evidenceId, versionId)).StatusCode);
        var history = await admin.GetStringAsync(routinePath + "/history?competencia=" + month);
        Assert.Contains("Evidência registrada", WebUtility.HtmlDecode(history));
        Assert.Contains(title + " · Versão 1", WebUtility.HtmlDecode(history));
        Assert.DoesNotContain("<script>evidencia</script>", history);
        Assert.Equal(HttpStatusCode.NotFound, (await PostFiscalEvidence(admin, path, "Withdraw", token, "2041-03", evidenceId)).StatusCode);
        Assert.All(await Task.WhenAll(PostFiscalEvidence(admin, path, "Withdraw", token, month, evidenceId),
            PostFiscalEvidence(colleague, path, "Withdraw", colleagueToken, month, evidenceId)),
            result => Assert.Equal(HttpStatusCode.Redirect, result.StatusCode));
        Assert.Equal(HttpStatusCode.Redirect, (await PostFiscalEvidence(admin, path, "Record", token, month, evidenceId, versionId)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            Assert.NotNull((await db.Set<FiscalRoutineEvidence>().SingleAsync(row => row.Id == evidenceId)).RemovedAt);
            var documents = scope.ServiceProvider.GetRequiredService<IClientDocumentRepository>();
            var document = (await documents.GetAsync(documentId, default))!;
            document.Classify(await db.TeamMembers.SingleAsync(row => row.Id == adminId), title,
                ClientDocumentCategory.Fiscal, period, DateTimeOffset.UtcNow);
            documents.AddActivity(document.Activities.Last());
            await db.SaveChangesAsync();
        }
        var replacementId = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Redirect, (await PostFiscalEvidence(admin, path, "Record", token, month, replacementId, versionId)).StatusCode);
        await VerifyEvidenceProtection(factory, evidenceId, replacementId, routineId, documentId, adminId);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>();
            var routine = (await service.GetAsync(adminId, clientId, period, default)).Routine!;
            foreach (var step in routine.Steps) await service.CompleteAsync(adminId, clientId, period, step, default);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await PostFiscalEvidence(admin, path, "Withdraw", token, month, replacementId)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostFiscalEvidence(admin, path, "Record", token, month, Guid.NewGuid(), newerVersionId)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await PostFiscalEvidence(admin, path, "Record", token, month, evidenceId, versionId)).StatusCode);
        html = await admin.GetStringAsync(page);
        Assert.DoesNotContain("Registrar como evidência", html);
        Assert.DoesNotContain("Retirar evidência", html);
        Assert.Contains("Baixar versão registrada", html);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            Assert.Equal(2, await db.Set<FiscalRoutineEvidence>().CountAsync(row => row.RoutineId == routineId));
            var audit = await db.AuditEvents.Where(row => row.ObjectId == routineId && row.Action.StartsWith("fiscal_routine.evidence_")).ToArrayAsync();
            Assert.Equal(2, audit.Count(row => row.Action == "fiscal_routine.evidence_recorded"));
            Assert.Single(audit, row => row.Action == "fiscal_routine.evidence_withdrawn");
            Assert.All(audit, row => { Assert.DoesNotContain(title, row.MetadataJson); Assert.DoesNotContain("ficticio.pdf", row.MetadataJson); });
        }
    }

    private static async Task VerifyEvidenceProtection(AccountingOfficeApiFactory factory, Guid removedId,
        Guid activeId, Guid routineId, Guid documentId, Guid adminId)
    {
        foreach (var mutation in new[] { "delete", "rewrite", "reactivate" })
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var row = await db.Set<FiscalRoutineEvidence>().SingleAsync(item => item.Id == removedId);
            if (mutation == "delete") db.Remove(row);
            if (mutation == "rewrite") db.Entry(row).Property(item => item.RecordedAt).CurrentValue = DateTimeOffset.UtcNow.AddDays(1);
            if (mutation == "reactivate") { db.Entry(row).Property(item => item.RemovedAt).CurrentValue = null; db.Entry(row).Property(item => item.RemovedById).CurrentValue = null; }
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var active = await db.Set<FiscalRoutineEvidence>().SingleAsync(item => item.Id == activeId);
            var routine = await db.Set<FiscalRoutine>().SingleAsync(item => item.Id == routineId);
            var document = await db.ClientDocuments.Include(item => item.Versions).SingleAsync(item => item.Id == documentId);
            db.Set<FiscalRoutineEvidence>().Add(FiscalRoutineEvidence.Record(Guid.NewGuid(), routine,
                document, document.Versions.Single(item => item.Id == active.VersionId), adminId, DateTimeOffset.UtcNow));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
    }

    private static StoredClientDocumentData EvidenceFile() => new(Guid.NewGuid().ToString("N"), "ficticio.pdf", "application/pdf", 42, new string('a', 64));
    private static Task<HttpResponseMessage> PostFiscalEvidence(HttpClient browser, string path, string handler,
        string token, string month, Guid evidenceId, Guid? versionId = null) => browser.PostAsync(path + "?handler=" + handler,
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token,
                ["competencia"] = month, ["evidenceId"] = evidenceId.ToString(), ["versionId"] = versionId?.ToString() ?? "" }));
}

