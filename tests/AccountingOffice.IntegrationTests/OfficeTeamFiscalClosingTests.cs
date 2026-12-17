using System.Net;
using AccountingOffice.Application.Routines;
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
    public async Task Fiscal_closing_preserves_the_selected_model_and_only_counts_one_authorized_release()
    {
        await using var scenario = await TemplateScenario();
        var month = SlaMonth;
        var previous = month.AddMonths(-1);
        var pendingId = Guid.NewGuid();
        var family = Guid.NewGuid();
        Guid revisionId, versionId, routineId;

        await DependencyRoutine(scenario, previous, 2);
        await using (var setup = scenario.Factory.Services.CreateAsyncScope())
        {
            var services = setup.ServiceProvider;
            var routines = services.GetRequiredService<IFiscalRoutineService>();
            var catalog = services.GetRequiredService<IFiscalTemplateCatalog>();
            revisionId = await catalog.PublishAsync(scenario.AdminId,
                SelectionDraft(family, 0, month, "Modelo original"), default);
            var preview = await routines.PreviewStartAsync(scenario.MemberId, scenario.ClientId, month, family, null, default);
            await routines.StartAsync(scenario.MemberId, scenario.ClientId, month, preview.Selection, default);
            await catalog.PublishAsync(scenario.AdminId, SelectionDraft(family, 1, month.AddMonths(1), "Revisão seguinte"), default);
            await routines.PlanAsync(scenario.AdminId, scenario.ClientId, month, scenario.MemberId, month.AddDays(10), default);
            await routines.AssignReviewerAsync(scenario.AdminId, scenario.ClientId, month, scenario.AdminId, default);
            routineId = (await routines.GetAsync(scenario.AdminId, scenario.ClientId, month, default)).Routine!.Id;
            await services.GetRequiredService<IFiscalRoutineDependencyService>().AddDependencyAsync(
                scenario.AdminId, scenario.ClientId, month, Guid.NewGuid(), previous, "Conferir mês anterior", default);

            var db = services.GetRequiredService<AccountingOfficeDbContext>();
            var client = await db.Clients.SingleAsync(row => row.Id == scenario.ClientId);
            var document = ClientDocument.Create(client.OfficeId, client.Id, ClientDocumentActorKind.OfficeMember,
                scenario.AdminId, "Documento fiscal fictício", ClientDocumentCategory.Fiscal, month,
                EvidenceFile(), scenario.Factory.Clock.UtcNow);
            db.ClientDocuments.Add(document);
            await db.SaveChangesAsync();
            versionId = document.Versions.Single().Id;
            await services.GetRequiredService<IFiscalRoutineEvidenceService>().RecordAsync(
                scenario.MemberId, scenario.ClientId, month, Guid.NewGuid(), versionId, default);
            await routines.OpenPendingItemAsync(scenario.MemberId, scenario.ClientId, month, pendingId, "Conferir documento", default);
        }

        await PlanSla(scenario, 0);
        scenario.Factory.Clock.FixedNow = (await ReadSla(scenario)).Sla!.DueAt;
        var path = $"/clients/{scenario.ClientId}/fiscal-routine";
        var period = month.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
        var page = path + "?competencia=" + period;
        var memberToken = ExtractAntiforgeryToken(await scenario.Colleague.GetStringAsync(page));
        var adminToken = ExtractAntiforgeryToken(await scenario.Admin.GetStringAsync(page));

        async Task<HttpStatusCode> Complete(HttpClient browser, string token, FiscalRoutineStep step)
        {
            using var response = await PostFiscalRoutine(browser, path, "Complete", token, period, step.ToString());
            return response.StatusCode;
        }
        Task<HttpStatusCode> Release() => Complete(scenario.Admin, adminToken, FiscalRoutineStep.ReleaseForExternalProcessing);

        async Task VerifyState(int steps, bool released)
        {
            await using var read = scenario.Factory.Services.CreateAsyncScope();
            var db = read.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var routine = await db.Set<FiscalRoutine>().AsNoTracking().SingleAsync(row => row.Id == routineId);
            Assert.Equal(steps, routine.CompletedSteps);
            Assert.Equal(revisionId, routine.TemplateRevisionId);
            Assert.Equal("Modelo original conferir", routine.ReviewTitle);
            Assert.Equal(scenario.MemberId, routine.AssigneeId);
            Assert.Equal(scenario.AdminId, routine.ReviewerId);
            var evidence = await db.Set<FiscalRoutineEvidence>().SingleAsync(row => row.RoutineId == routineId);
            Assert.Equal(versionId, evidence.VersionId);
            Assert.Equal(steps, await db.AuditEvents.CountAsync(row => row.ObjectId == routineId
                && row.Action == "fiscal_routine.step_completed"));
            var detail = await ReadSla(scenario);
            Assert.Equal(released ? FiscalSlaStatus.Met : FiscalSlaStatus.Tracking, detail.Status);
            Assert.Equal(released ? 2 : 1, detail.History.Count);
            Assert.Equal(released ? scenario.AdminId : (Guid?)null, detail.Sla!.ReleasedById);
            Assert.Equal(released ? scenario.Factory.Clock.UtcNow : (DateTimeOffset?)null, detail.Sla.ReleasedAt);
            var metrics = await read.ServiceProvider.GetRequiredService<IFiscalMetricsQuery>()
                .ReadAsync(scenario.AdminId, month, 1, default);
            Assert.Equal(released ? 1 : 0, metrics.Totals.Completed);
            Assert.Equal(released ? 0 : 1, metrics.Totals.Open);
            Assert.Equal(released ? 1 : 0, metrics.Sla.WithResult);
            Assert.Equal(released ? 100m : (decimal?)null, metrics.Sla.CompliancePercent);
        }

        Assert.Equal(HttpStatusCode.Redirect, await Complete(scenario.Colleague, memberToken, FiscalRoutineStep.ReviewDocuments));
        Assert.Equal(HttpStatusCode.BadRequest, await Complete(scenario.Colleague, memberToken, FiscalRoutineStep.ResolvePendingItems));
        await VerifyState(1, false);
        await using (var scope = scenario.Factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>().ResolvePendingItemAsync(
                scenario.MemberId, scenario.ClientId, month, pendingId, default);
        }
        Assert.Equal(HttpStatusCode.Redirect, await Complete(scenario.Colleague, memberToken, FiscalRoutineStep.ResolvePendingItems));
        Assert.Equal(HttpStatusCode.BadRequest, await Release());
        await VerifyState(2, false);
        Assert.Equal(HttpStatusCode.BadRequest, await RecordApuracaoAsync("AP-01"));
        await DependencyRoutine(scenario, previous, 3);
        Assert.Equal(HttpStatusCode.Forbidden, await Complete(scenario.Colleague, memberToken, FiscalRoutineStep.ReleaseForExternalProcessing));
        await VerifyState(2, false);

        await using (var scope = scenario.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            await db.Database.ExecuteSqlRawAsync("""
                CREATE FUNCTION closing_audit_probe() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF NEW."ObjectType" = 'FiscalRoutineSla' THEN RAISE EXCEPTION 'closing audit probe'; END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER closing_audit_probe BEFORE INSERT ON audit_events
                    FOR EACH ROW EXECUTE FUNCTION closing_audit_probe();
                """);
            try
            {
                var failure = await Assert.ThrowsAsync<DbUpdateException>(() => ReleaseSlaRoutine(scenario));
                Assert.Contains("closing audit probe", failure.GetBaseException().Message);
                await VerifyState(2, false);
            }
            finally
            {
                await db.Database.ExecuteSqlRawAsync("DROP TRIGGER closing_audit_probe ON audit_events; DROP FUNCTION closing_audit_probe();");
            }
        }

        Assert.All(await Task.WhenAll(Release(), Release()), status => Assert.Equal(HttpStatusCode.Redirect, status));
        Assert.Equal(HttpStatusCode.Redirect, await Release());
        await VerifyState(3, true);

        async Task<HttpStatusCode> RecordApuracaoAsync(string reference)
        {
            using var response = await scenario.Admin.PostAsync(page + "&handler=RecordExternalProcessing",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["competencia"] = period,
                    ["reference"] = reference,
                    ["__RequestVerificationToken"] = adminToken,
                }));
            return response.StatusCode;
        }

        var awaitingProcessing = await scenario.Admin.GetStringAsync(page);
        Assert.Contains("Aguardando registro da apuração", WebUtility.HtmlDecode(awaitingProcessing));
        Assert.All(await Task.WhenAll(RecordApuracaoAsync(" AP-01 "), RecordApuracaoAsync("AP-01")),
            status => Assert.Equal(HttpStatusCode.Redirect, status));
        var reported = await scenario.Admin.GetStringAsync(page);
        Assert.Contains("Referência AP-01", WebUtility.HtmlDecode(reported));
        await using var processedScope = scenario.Factory.Services.CreateAsyncScope();
        var processedDb = processedScope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var processed = await processedDb.Set<FiscalRoutine>().AsNoTracking().SingleAsync(row => row.Id == routineId);
        Assert.Equal(scenario.AdminId, processed.ExternalProcessedById);
        Assert.Equal(scenario.Factory.Clock.UtcNow, processed.ExternalProcessedAt);
        Assert.Equal("AP-01", processed.ExternalProcessingReference);
        Assert.Single(await processedDb.AuditEvents.AsNoTracking()
            .Where(entry => entry.ObjectId == routineId && entry.Action == "fiscal_routine.external_processed").ToListAsync());
        await VerifyState(3, true);

        async Task<HttpStatusCode> RecordDeliveryAsync(string recipient)
        {
            using var response = await scenario.Admin.PostAsync(page + "&handler=RecordDelivery",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["competencia"] = period,
                    ["versionId"] = versionId.ToString(),
                    ["recipient"] = recipient,
                    ["deliveredOn"] = processed.Period.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                    ["channel"] = "Email",
                    ["reference"] = "Envio fiscal fictício",
                    ["__RequestVerificationToken"] = adminToken,
                }));
            return response.StatusCode;
        }

        Assert.Equal(HttpStatusCode.BadRequest, await RecordDeliveryAsync("Destinatário fictício"));
        await using (var approvalScope = scenario.Factory.Services.CreateAsyncScope())
        {
            var approvalDb = approvalScope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var document = await approvalDb.ClientDocuments.SingleAsync(row => row.ClientId == scenario.ClientId && row.Competence == month);
            var member = await approvalDb.Set<AccountingOffice.Domain.Identity.TeamMember>().SingleAsync(row => row.Id == scenario.AdminId);
            var now = scenario.Factory.Clock.UtcNow;
            document.Classify(member, document.Title, document.Category, document.Competence, now);
            document.CompleteReview(member, now);
            await approvalDb.SaveChangesAsync();
        }

        Assert.All(await Task.WhenAll(RecordDeliveryAsync("Destinatário fictício"), RecordDeliveryAsync("Destinatário fictício")),
            status => Assert.Equal(HttpStatusCode.Redirect, status));
        var deliveryPage = WebUtility.HtmlDecode(await scenario.Admin.GetStringAsync(page));
        Assert.Contains("Envio fiscal fictício", deliveryPage);
        Assert.Contains("Baixar versão entregue", deliveryPage);
        var delivery = await processedDb.Set<FiscalDelivery>().AsNoTracking().SingleAsync(row => row.RoutineId == routineId);
        Assert.Equal(versionId, delivery.VersionId);
        Assert.Equal(scenario.AdminId, delivery.RecordedById);
        Assert.Single(await processedDb.AuditEvents.AsNoTracking()
            .Where(entry => entry.ObjectId == routineId && entry.Action == "fiscal_routine.delivery_recorded").ToListAsync());
        var unchangedDocument = await processedDb.ClientDocuments.AsNoTracking().SingleAsync(row => row.ClientId == scenario.ClientId && row.Competence == month);
        Assert.Equal(ClientDocumentStatus.ReadyForDelivery, unchangedDocument.Status);
        Assert.Null(unchangedDocument.DeliveredVersionId);
    }
}
