using System.Net;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    private static FiscalTemplateDraft SelectionDraft(Guid templateId, int revision, DateOnly from, string label) =>
        new(templateId, revision, label, "Fiscal", "Comércio", from,
            new(label + " conferir", label + " pendências", label + " liberar"));

    [Fact]
    public async Task Fiscal_model_selection_uses_competence_revision_and_keeps_immutable_origin_in_http_and_database()
    {
        await using var s = await TemplateScenario(completedFiscal: true);
        var family = Guid.NewGuid();
        Guid firstId, secondId;
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var catalog = scope.ServiceProvider.GetRequiredService<IFiscalTemplateCatalog>();
            firstId = await catalog.PublishAsync(s.AdminId, SelectionDraft(family, 0, new(2045, 1, 1), "A <script>ficticio</script>"), default);
            secondId = await catalog.PublishAsync(s.AdminId, SelectionDraft(family, 1, new(2045, 4, 1), "B futuro"), default);
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => catalog.ListAsync(s.MemberId, 1, default));
        }
        var path = $"/clients/{s.ClientId}/fiscal-routine";
        var response = await s.Colleague.GetAsync(path + "?competencia=2045-03&modelo=" + family);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains(firstId.ToString(), html);
        Assert.DoesNotContain(secondId.ToString(), html);
        Assert.DoesNotContain("<script>ficticio</script>", html);
        Assert.Contains("A <script>ficticio</script> conferir", WebUtility.HtmlDecode(html));
        var fields = ModelSelectionFields(ExtractAntiforgeryToken(html), "2045-03", new(firstId, null), family);
        Assert.Equal(HttpStatusCode.Redirect, (await s.Colleague.PostAsync(path + "?handler=Start",
            new FormUrlEncodedContent(fields))).StatusCode);
        Guid routineId;
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var routines = services.GetRequiredService<IFiscalRoutineService>();
            var model = (await routines.GetAsync(s.MemberId, s.ClientId, new(2045, 3, 1), default));
            routineId = model.Routine!.Id;
            Assert.Equal(firstId, model.Routine.TemplateRevisionId);
            Assert.Null(model.Routine.ChecklistRevisionId);
            Assert.Equal(1, model.TemplateOrigin!.Revision);
            Assert.Equal(family, model.TemplateOrigin.TemplateId);
            Assert.Contains("A <script>", model.Routine.ReviewTitle);
            var april = await routines.PreviewStartAsync(s.MemberId, s.ClientId, new(2045, 4, 1), family, null, default);
            Assert.Equal(secondId, april.Selection.TemplateRevisionId);
            await routines.StartAsync(s.MemberId, s.ClientId, new(2045, 4, 1), april.Selection, default);
            var catalog = services.GetRequiredService<IFiscalTemplateCatalog>();
            await catalog.PublishAsync(s.AdminId, SelectionDraft(family, 2, new(2045, 5, 1), "C posterior"), default);
            await services.GetRequiredService<IFiscalChecklistSettings>().UpdateAsync(s.AdminId,
                new("Padrão novo", "Pendências padrão", "Liberação padrão"), default);
            var original = await routines.GetAsync(s.MemberId, s.ClientId, new(2045, 3, 1), default);
            Assert.Equal(firstId, original.Routine!.TemplateRevisionId);
            Assert.Equal(model.Routine.GetChecklist(), original.Routine.GetChecklist());
            Assert.Equal(model.TemplateOrigin, original.TemplateOrigin);
            var standard = await routines.PreviewStartAsync(s.MemberId, s.ClientId, new(2045, 6, 1), null, null, default);
            Assert.Null(standard.Origin);
            Assert.NotNull(standard.Selection.ChecklistRevisionId);
            await routines.StartAsync(s.MemberId, s.ClientId, new(2045, 6, 1), standard.Selection, default);
            var defaultRoutine = (await routines.GetAsync(s.MemberId, s.ClientId, new(2045, 6, 1), default)).Routine!;
            Assert.Null(defaultRoutine.TemplateRevisionId);
            Assert.Equal(standard.Selection.ChecklistRevisionId, defaultRoutine.ChecklistRevisionId);
            Assert.Equal(standard.Checklist, defaultRoutine.GetChecklist());
            var db = services.GetRequiredService<AccountingOfficeDbContext>();
            var legacy = await db.Set<FiscalRoutine>().AsNoTracking().SingleAsync(row => row.ClientId == s.ClientId
                && row.Period == new DateOnly(2026, 11, 1));
            Assert.Null(legacy.TemplateRevisionId);
            Assert.True(legacy.IsComplete);
            Assert.Equal(FiscalChecklist.Default, legacy.GetChecklist());
            var audit = await db.AuditEvents.SingleAsync(row => row.ObjectId == routineId && row.Action == "fiscal_routine.started");
            Assert.Contains(firstId.ToString(), audit.MetadataJson);
            Assert.Contains("2045-03", audit.MetadataJson);
            await routines.CompleteAsync(s.MemberId, s.ClientId, new(2045, 3, 1), FiscalRoutineStep.ReviewDocuments, default);
            var history = await services.GetRequiredService<IFiscalRoutineHistoryQuery>()
                .ReadAsync(s.MemberId, s.ClientId, new(2045, 3, 1), default);
            Assert.Contains(history.Entries, row => row.Description == "Rotina iniciada" && row.Detail!.Contains("Revisão 1", StringComparison.Ordinal));
            Assert.Contains(history.Entries, row => row.Description == "Etapa concluída" && row.Detail == model.Routine.ReviewTitle);
        }
        html = await s.Colleague.GetStringAsync(path + "?competencia=2045-03");
        Assert.Contains("Revisão 1", WebUtility.HtmlDecode(html));
        Assert.DoesNotContain("C posterior", html);
        var historyHtml = await s.Colleague.GetStringAsync(path + "/history?competencia=2045-03");
        Assert.DoesNotContain("<script>ficticio</script>", historyHtml);
        Assert.Contains("Revisão 1", WebUtility.HtmlDecode(historyHtml));
        foreach (var name in new[] { nameof(FiscalRoutine.TemplateRevisionId), nameof(FiscalRoutine.ChecklistRevisionId),
            nameof(FiscalRoutine.ReviewTitle), nameof(FiscalRoutine.PendingTitle), nameof(FiscalRoutine.ReleaseTitle) })
        foreach (var synchronous in new[] { false, true })
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var routine = await db.Set<FiscalRoutine>().SingleAsync(row => row.Id == routineId);
            db.Entry(routine).Property(name).CurrentValue = name.EndsWith("Id", StringComparison.Ordinal)
                ? name == nameof(FiscalRoutine.TemplateRevisionId) ? null : Guid.NewGuid() : "Título proibido";
            if (synchronous) Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
            else await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task Fiscal_model_selection_rechecks_stale_previews_and_whole_batches_before_creating_and_is_idempotent()
    {
        await using var s = await TemplateScenario();
        var family = Guid.NewGuid();
        var period = new DateOnly(2046, 2, 1);
        FiscalRoutineModelSelection stale;
        Guid otherId, foreignId;
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var db = services.GetRequiredService<AccountingOfficeDbContext>();
            var catalog = services.GetRequiredService<IFiscalTemplateCatalog>();
            await catalog.PublishAsync(s.AdminId, SelectionDraft(family, 0, new(2046, 1, 1), "A"), default);
            var routines = services.GetRequiredService<IFiscalRoutineService>();
            stale = (await routines.PreviewGenerationAsync(s.AdminId, period, family, null, default)).Model!.Selection;
            await catalog.PublishAsync(s.AdminId, SelectionDraft(family, 1, period, "B"), default);
            otherId = await db.Clients.Where(row => row.LegalName == "Outra empresa fiscal").Select(row => row.Id).SingleAsync();
            foreignId = await db.Clients.Where(row => row.LegalName == "Cliente externo da fixture").Select(row => row.Id).SingleAsync();
            await Assert.ThrowsAsync<DomainConflictException>(() => routines.GenerateAsync(s.AdminId, period,
                [s.ClientId, otherId], stale, default));
            Assert.False(await db.Set<FiscalRoutine>().AnyAsync(row => row.Period == period));
        }
        var path = "/clients/fiscal-routines/generate";
        var page = await s.Admin.GetStringAsync(path + "?competencia=2046-02&modelo=" + family);
        var fields = ModelSelectionFields(ExtractAntiforgeryToken(page), "2046-02", stale, family);
        fields["ClientIds"] = s.ClientId.ToString();
        var conflict = await s.Admin.PostAsync(path, new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.Redirect, conflict.StatusCode);
        var refreshed = WebUtility.HtmlDecode(await s.Admin.GetStringAsync(conflict.Headers.Location!));
        Assert.Contains("Confira uma nova prévia", refreshed);
        Assert.Contains("B conferir", refreshed);
        FiscalRoutineModelSelection current;
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var routines = services.GetRequiredService<IFiscalRoutineService>();
            var db = services.GetRequiredService<AccountingOfficeDbContext>();
            Assert.False(await db.Set<FiscalRoutine>().AnyAsync(row => row.Period == period));
            current = (await routines.PreviewGenerationAsync(s.AdminId, period, family, null, default)).Model!.Selection;
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => routines.GenerateAsync(s.AdminId, period,
                [s.ClientId, foreignId], current, default));
            Assert.False(await db.Set<FiscalRoutine>().AnyAsync(row => row.Period == period));
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => routines.PreviewStartAsync(s.MemberId, otherId, period, family, null, default));
            var memberPreview = await routines.PreviewGenerationAsync(s.MemberId, period, family, null, default);
            Assert.Equal(s.ClientId, Assert.Single(memberPreview.Clients).Id);
            var result = await routines.GenerateAsync(s.AdminId, period, [s.ClientId, otherId], current, default);
            Assert.Equal(new FiscalRoutineGenerationResult(2, 0), result);
            await routines.StartAsync(s.AdminId, s.ClientId, period, stale, default);
            Assert.Equal(new FiscalRoutineGenerationResult(0, 2),
                await routines.GenerateAsync(s.AdminId, period, [s.ClientId, otherId], stale, default));
            var rows = await db.Set<FiscalRoutine>().AsNoTracking().Where(row => row.Period == period).ToArrayAsync();
            Assert.Equal(2, rows.Length);
            Assert.All(rows, row => Assert.Equal(current.TemplateRevisionId, row.TemplateRevisionId));
        }
        var concurrentPeriod = period.AddMonths(1);
        async Task StartOrGenerate(bool batch)
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            var routines = scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>();
            if (batch) await routines.GenerateAsync(s.AdminId, concurrentPeriod, [s.ClientId, otherId], current, default);
            else await routines.StartAsync(s.MemberId, s.ClientId, concurrentPeriod, current, default);
        }
        await Task.WhenAll(StartOrGenerate(true), StartOrGenerate(false));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var rows = await db.Set<FiscalRoutine>().AsNoTracking().Where(row => row.Period == concurrentPeriod).ToArrayAsync();
            Assert.Equal(2, rows.Length);
            Assert.All(rows, row => Assert.Equal(current.TemplateRevisionId, row.TemplateRevisionId));
            var ids = rows.Select(row => row.Id).ToArray();
            Assert.Equal(2, await db.AuditEvents.CountAsync(row => ids.Contains(row.ObjectId) && row.Action == "fiscal_routine.started"));
        }
        var successfulFields = ModelSelectionFields(ExtractAntiforgeryToken(page), "2046-04", current, family);
        var batchPayload = successfulFields.Concat(new[]
        {
            new KeyValuePair<string, string>("ClientIds", s.ClientId.ToString()),
            new KeyValuePair<string, string>("ClientIds", otherId.ToString()),
        });
        Assert.Equal(HttpStatusCode.Redirect, (await s.Admin.PostAsync(path, new FormUrlEncodedContent(batchPayload))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Admin.PostAsync(path, new FormUrlEncodedContent(
            batchPayload.Where(row => row.Key != "__RequestVerificationToken")))).StatusCode);
        var individualPath = $"/clients/{s.ClientId}/fiscal-routine";
        var oldDefaultPage = await s.Admin.GetStringAsync(individualPath + "?competencia=2046-09");
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            Assert.Equal(2, await db.Set<FiscalRoutine>().CountAsync(row => row.Period == new DateOnly(2046, 4, 1)
                && row.TemplateRevisionId == current.TemplateRevisionId));
            await scope.ServiceProvider.GetRequiredService<IFiscalChecklistSettings>().UpdateAsync(s.AdminId,
                new("Padrão alterado", "Pendências", "Liberação"), default);
        }
        var oldDefaultFields = ModelSelectionFields(ExtractAntiforgeryToken(oldDefaultPage), "2046-09", new(null, null), null);
        var staleDefault = await s.Admin.PostAsync(individualPath + "?handler=Start", new FormUrlEncodedContent(oldDefaultFields));
        Assert.Equal(HttpStatusCode.Redirect, staleDefault.StatusCode);
        Assert.Contains("O padrão do escritório mudou", WebUtility.HtmlDecode(await s.Admin.GetStringAsync(staleDefault.Headers.Location!)));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
            Assert.False(await scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>()
                .Set<FiscalRoutine>().AnyAsync(row => row.Period == new DateOnly(2046, 9, 1)));
    }

    [Fact]
    public async Task Fiscal_model_selection_rejects_invalid_origins_permissions_future_revisions_and_changed_standard()
    {
        await using var s = await TemplateScenario();
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<AccountingOfficeDbContext>();
        var routines = services.GetRequiredService<IFiscalRoutineService>();
        var period = new DateOnly(2047, 1, 1);
        var old = (await routines.PreviewStartAsync(s.MemberId, s.ClientId, period, null, null, default)).Selection;
        Assert.Null(old.ChecklistRevisionId);
        await services.GetRequiredService<IFiscalChecklistSettings>().UpdateAsync(s.AdminId,
            new("Novo padrão", "Pendências", "Liberação"), default);
        await Assert.ThrowsAsync<DomainConflictException>(() => routines.StartAsync(s.MemberId, s.ClientId, period, old, default));
        await Assert.ThrowsAsync<DomainValidationException>(() => routines.StartAsync(s.AdminId, s.ClientId, period,
            new(Guid.NewGuid(), Guid.NewGuid()), default));
        await Assert.ThrowsAsync<DomainValidationException>(() => routines.StartAsync(s.AdminId, s.ClientId, period,
            new(Guid.Empty, null), default));
        await Assert.ThrowsAsync<DomainValidationException>(() => routines.PreviewStartAsync(s.AdminId, s.ClientId, period, null,
            new string('a', 121), default));
        await Assert.ThrowsAsync<DomainValidationException>(() => routines.PreviewStartAsync(s.AdminId, s.ClientId, period, Guid.Empty, null, default));
        await Assert.ThrowsAsync<DomainValidationException>(() => routines.StartAsync(s.AdminId, s.ClientId, period.AddDays(1), old, default));
        var catalog = services.GetRequiredService<IFiscalTemplateCatalog>();
        var future = await catalog.PublishAsync(s.AdminId, SelectionDraft(Guid.NewGuid(), 0, period.AddMonths(1), "Futuro"), default);
        await Assert.ThrowsAsync<DomainValidationException>(() => routines.StartAsync(s.AdminId, s.ClientId, period, new(future, null), default));
        var foreign = await db.TeamMembers.SingleAsync(row => row.Email == "foreign@example.com");
        db.Entry(foreign).Property(row => row.IsActive).CurrentValue = true;
        await db.SaveChangesAsync();
        var foreignRevision = await catalog.PublishAsync(foreign.Id, SelectionDraft(Guid.NewGuid(), 0, period, "Externo"), default);
        var foreignFamily = (await db.Set<FiscalTemplateRevision>().SingleAsync(row => row.Id == foreignRevision)).TemplateId;
        await Assert.ThrowsAsync<DomainNotFoundException>(() => routines.StartAsync(s.AdminId, s.ClientId, period,
            new(foreignRevision, null), default));
        await Assert.ThrowsAsync<DomainNotFoundException>(() => routines.PreviewStartAsync(s.AdminId, s.ClientId, period,
            foreignFamily, null, default));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => routines.PreviewStartAsync(s.ContactId, s.ClientId, period, null, null, default));
        var admin = await db.TeamMembers.SingleAsync(row => row.Id == s.AdminId);
        var unassigned = new TeamMember(admin.OfficeId, "semcarteira@example.com", "Sem carteira", TeamRole.Analyst, DateTimeOffset.UtcNow);
        var viewer = new TeamMember(admin.OfficeId, "viewer-catalog@example.com", "Leitor", TeamRole.Viewer, DateTimeOffset.UtcNow);
        db.TeamMembers.AddRange(unassigned, viewer);
        await db.SaveChangesAsync();
        Assert.Null((await routines.PreviewGenerationAsync(unassigned.Id, period, null, null, default)).Model);
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => routines.PreviewStartAsync(viewer.Id, s.ClientId, period, null, null, default));
        var member = await db.TeamMembers.SingleAsync(row => row.Id == s.MemberId);
        db.Entry(member).Property(row => row.IsActive).CurrentValue = false;
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => routines.PreviewStartAsync(s.MemberId, s.ClientId, period, null, null, default));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => routines.StartAsync(s.MemberId, s.ClientId, period, old, default));
        Assert.False(await db.Set<FiscalRoutine>().AnyAsync(row => row.Period == period));
    }

    [Fact]
    public async Task Fiscal_model_selection_search_is_bounded_and_preserves_selected_option_without_cross_office_data()
    {
        await using var s = await TemplateScenario();
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var actor = await db.TeamMembers.SingleAsync(row => row.Id == s.AdminId);
        var period = new DateOnly(2048, 1, 1);
        for (var i = 0; i < 51; i++)
            db.Set<FiscalTemplateRevision>().Add(new(actor, Guid.NewGuid(), null, "A modelo " + i,
                "Fiscal", "Comércio", period, FiscalChecklist.Default, DateTimeOffset.UtcNow));
        var chosen = new FiscalTemplateRevision(actor, Guid.NewGuid(), null, "Z especial", "Fiscal", "Perfil único",
            period, FiscalChecklist.Default, DateTimeOffset.UtcNow);
        db.Add(chosen);
        await db.SaveChangesAsync();
        var routines = scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>();
        var preview = await routines.PreviewStartAsync(s.MemberId, s.ClientId, period, chosen.TemplateId, null, default);
        Assert.True(preview.HasMoreOptions);
        Assert.Equal(51, preview.Options.Count);
        Assert.Contains(preview.Options, row => row.TemplateId == chosen.TemplateId);
        var filtered = await routines.PreviewStartAsync(s.MemberId, s.ClientId, period, null, "PERFIL ÚNICO", default);
        Assert.Equal(chosen.TemplateId, Assert.Single(filtered.Options).TemplateId);
        Assert.False(filtered.HasMoreOptions);
        Assert.Empty((await routines.PreviewStartAsync(s.MemberId, s.ClientId, period, null, "ausente", default)).Options);
    }

    private static Dictionary<string, string> ModelSelectionFields(string token, string period,
        FiscalRoutineModelSelection choice, Guid? family) => new()
    {
        ["__RequestVerificationToken"] = token, ["Competencia"] = period,
        ["confirmModel"] = "true", ["templateRevisionId"] = choice.TemplateRevisionId?.ToString() ?? "",
        ["checklistRevisionId"] = choice.ChecklistRevisionId?.ToString() ?? "", ["modelo"] = family?.ToString() ?? "",
    };
}
