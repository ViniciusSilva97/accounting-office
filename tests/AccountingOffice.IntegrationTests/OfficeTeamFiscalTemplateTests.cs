using System.Net;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    private const string TemplateListPath = "/clients/fiscal-routines/templates";
    private const string TemplateEditPath = TemplateListPath + "/edit";
    private static Task<OfficeScenario> TemplateScenario(bool completedFiscal = false) =>
        OfficeScenario.CreateAsync(completedFiscal: completedFiscal,
            databaseConnection: Environment.GetEnvironmentVariable("TEST_DATABASE_CONNECTION") ?? DefaultConnection);

    [Fact]
    public async Task Fiscal_template_preview_publication_history_and_http_validation_preserve_existing_routines()
    {
        await using var s = await TemplateScenario(completedFiscal: true);
        using var anonymous = Browser(s.Factory);
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync(TemplateListPath)).StatusCode);
        Denied(await s.Colleague.GetAsync(TemplateListPath));
        Denied(await s.Colleague.GetAsync(TemplateEditPath));
        Assert.Contains(TemplateListPath, await s.Admin.GetStringAsync("/clients/fiscal-routines"));
        var page = await s.Admin.GetAsync(TemplateEditPath);
        Assert.True(page.Headers.CacheControl?.NoStore);
        var html = await page.Content.ReadAsStringAsync();
        Assert.DoesNotContain("readonly=\"readonly\"", html);
        var token = ExtractAntiforgeryToken(html);
        var templateId = Guid.NewGuid();
        var fields = TemplateFields(templateId, 0, "2027-01");
        fields["Input.Name"] = "Comércio <script>ficticio</script>";
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Admin.PostAsync(TemplateEditPath + "?handler=Publish",
            new FormUrlEncodedContent(fields))).StatusCode);
        fields["__RequestVerificationToken"] = token;
        Denied(await s.Colleague.PostAsync(TemplateEditPath + "?handler=Publish", new FormUrlEncodedContent(fields)));
        var preview = await s.Admin.PostAsync(TemplateEditPath + "?handler=Preview", new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var previewHtml = await preview.Content.ReadAsStringAsync();
        Assert.Contains("Confirmar publicação", WebUtility.HtmlDecode(previewHtml));
        Assert.DoesNotContain("<script>ficticio</script>", previewHtml);
        Assert.Contains(fields["Input.Name"], WebUtility.HtmlDecode(previewHtml));
        Assert.Equal(HttpStatusCode.OK, (await s.Admin.PostAsync(TemplateEditPath + "?handler=Edit",
            new FormUrlEncodedContent(fields))).StatusCode);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            Assert.Empty(await db.Set<FiscalTemplateRevision>().ToArrayAsync());
            Assert.Equal(0, await db.AuditEvents.CountAsync(row => row.Action == "fiscal_template.published"));
        }
        var saved = await s.Admin.PostAsync(TemplateEditPath + "?handler=Publish", new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        Assert.Contains(templateId.ToString(), saved.Headers.Location!.ToString());
        Assert.Equal(HttpStatusCode.Conflict, (await s.Admin.PostAsync(TemplateEditPath + "?handler=Publish",
            new FormUrlEncodedContent(fields))).StatusCode);
        var detailPath = TemplateEditPath + "?id=" + templateId;
        var detail = await s.Admin.GetStringAsync(detailPath);
        Assert.Contains("Revisão 1", WebUtility.HtmlDecode(detail));
        Assert.Contains("readonly=\"readonly\"", detail);
        Assert.Contains("2027-02", detail);
        Assert.DoesNotContain("<script>ficticio</script>", await s.Admin.GetStringAsync(TemplateListPath));
        var next = TemplateFields(templateId, 1, "2027-02");
        next["__RequestVerificationToken"] = token;
        next["Input.Name"] = "Comércio revisado";
        next["Input.ReviewTitle"] = "Conferir lote atualizado";
        Assert.Equal(HttpStatusCode.Redirect, (await s.Admin.PostAsync(TemplateEditPath + "?handler=Publish",
            new FormUrlEncodedContent(next))).StatusCode);
        foreach (var invalid in new[] { "2027-01", "2027-13", "x", "0001-01" })
        {
            next["Input.ExpectedRevision"] = "2";
            next["Input.EffectiveFrom"] = invalid;
            var result = await s.Admin.PostAsync(TemplateEditPath + "?handler=Preview", new FormUrlEncodedContent(next));
            Assert.Equal(HttpStatusCode.OK, result.StatusCode);
            Assert.DoesNotContain("Confirmar publicação", WebUtility.HtmlDecode(await result.Content.ReadAsStringAsync()));
        }
        next["Input.EffectiveFrom"] = "2027-03";
        next["Input.Name"] = " ";
        Assert.DoesNotContain("Confirmar publicação", WebUtility.HtmlDecode(await (await s.Admin.PostAsync(
            TemplateEditPath + "?handler=Preview", new FormUrlEncodedContent(next))).Content.ReadAsStringAsync()));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var db = services.GetRequiredService<AccountingOfficeDbContext>();
            var rows = await db.Set<FiscalTemplateRevision>().OrderBy(row => row.Revision).ToArrayAsync();
            Assert.Equal(2, rows.Length);
            Assert.Equal(FiscalChecklist.Default, rows[0].GetChecklist());
            Assert.Equal("Conferir lote atualizado", rows[1].ReviewTitle);
            var audit = await db.AuditEvents.Where(row => row.Action == "fiscal_template.published").ToArrayAsync();
            Assert.Equal(2, audit.Length);
            Assert.All(rows, row => Assert.Single(audit, entry => entry.ObjectId == row.Id));
            var old = await db.Set<FiscalRoutine>().AsNoTracking().SingleAsync(row => row.ClientId == s.ClientId
                && row.Period == new DateOnly(2026, 11, 1));
            Assert.True(old.IsComplete);
            Assert.Equal(FiscalChecklist.Default, old.GetChecklist());
            Assert.Null(old.ChecklistRevisionId);
            await services.GetRequiredService<IFiscalRoutineService>().StartAsync(s.AdminId, s.ClientId,
                new(2027, 1, 1), default);
            var current = await db.Set<FiscalRoutine>().AsNoTracking().SingleAsync(row => row.ClientId == s.ClientId
                && row.Period == new DateOnly(2027, 1, 1));
            Assert.Equal(FiscalChecklist.Default, current.GetChecklist());
            Assert.Null(current.ChecklistRevisionId);
        }
    }

    [Fact]
    public async Task Fiscal_template_publication_is_serialized_scoped_paginated_and_immutable()
    {
        await using var s = await TemplateScenario();
        var templateId = Guid.NewGuid();
        var draft = new FiscalTemplateDraft(templateId, 0, "A modelo", "Fiscal", "Comércio",
            new(2027, 1, 1), FiscalChecklist.Default);
        async Task<bool> Publish()
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            try
            {
                await scope.ServiceProvider.GetRequiredService<IFiscalTemplateCatalog>().PublishAsync(s.AdminId, draft, default);
                return true;
            }
            catch (DomainConflictException) { return false; }
        }
        Assert.Single(await Task.WhenAll(Publish(), Publish()), result => result);
        Guid firstId;
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var catalog = scope.ServiceProvider.GetRequiredService<IFiscalTemplateCatalog>();
            firstId = (await catalog.GetAsync(s.AdminId, templateId, 1, default)).Latest.Id;
            var admin = await db.TeamMembers.SingleAsync(row => row.Id == s.AdminId);
            var foreign = await db.TeamMembers.SingleAsync(row => row.Email == "foreign@example.com");
            db.Entry(foreign).Property(row => row.IsActive).CurrentValue = true;
            var office = await db.Offices.SingleAsync(row => row.Id == admin.OfficeId);
            db.Entry(office).Property(row => row.Timezone).CurrentValue = "Pacific/Kiritimati";
            await db.SaveChangesAsync();
            await Assert.ThrowsAsync<DomainNotFoundException>(() => catalog.GetAsync(foreign.Id, templateId, 1, default));
            await catalog.PublishAsync(foreign.Id, draft with { TemplateId = Guid.NewGuid(), Name = "Segredo externo" }, default);
            for (var revision = 1; revision <= 20; revision++)
                await catalog.PublishAsync(s.AdminId, draft with { ExpectedRevision = revision,
                    EffectiveFrom = draft.EffectiveFrom.AddMonths(revision) }, default);
            for (var index = 0; index < 20; index++)
                await catalog.PublishAsync(s.AdminId, draft with { TemplateId = Guid.NewGuid(), Name = "B modelo " + index }, default);
            var history = await catalog.GetAsync(s.AdminId, templateId, 1, default);
            Assert.Equal("Pacific/Kiritimati", history.TimeZone.Id);
            Assert.Equal(21, history.Latest.Revision);
            Assert.Equal(20, history.Revisions.Count);
            Assert.True(history.HasNext);
            var lastPage = await catalog.GetAsync(s.AdminId, templateId, 2, default);
            Assert.Equal(firstId, Assert.Single(lastPage.Revisions).Id);
            Assert.False(lastPage.HasNext);
            var list = await catalog.ListAsync(s.AdminId, 1, default);
            Assert.Equal(20, list.Templates.Count);
            Assert.True(list.HasNext);
            Assert.Equal(21, list.Templates[0].Revision);
            Assert.Single((await catalog.ListAsync(s.AdminId, 2, default)).Templates);
            Assert.DoesNotContain(list.Templates, row => row.Name == "Segredo externo");
            Assert.Single((await catalog.ListAsync(foreign.Id, 1, default)).Templates);
            foreach (var invalidPage in new[] { 0, 10001 })
            {
                await Assert.ThrowsAsync<DomainValidationException>(() => catalog.ListAsync(s.AdminId, invalidPage, default));
                await Assert.ThrowsAsync<DomainValidationException>(() => catalog.GetAsync(s.AdminId, templateId, invalidPage, default));
            }
            await Assert.ThrowsAsync<DomainConflictException>(() => catalog.PreviewAsync(s.AdminId, draft, default));
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => catalog.ListAsync(s.MemberId, 1, default));
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => catalog.PublishAsync(s.MemberId, draft, default));
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => catalog.PreviewAsync(Guid.NewGuid(), draft, default));
            db.Entry(admin).Property(row => row.IsActive).CurrentValue = false;
            await db.SaveChangesAsync();
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => catalog.GetAsync(s.AdminId, templateId, 1, default));
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => catalog.PublishAsync(s.AdminId, draft, default));
        }
        foreach (var mutation in new[] { "update", "delete", "sync" })
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var revision = await db.Set<FiscalTemplateRevision>().SingleAsync(row => row.Id == firstId);
            if (mutation == "delete") db.Remove(revision);
            else db.Entry(revision).Property(row => row.Name).CurrentValue = "Alteração proibida";
            if (mutation == "sync") Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
            else await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task Fiscal_template_migration_is_additive_and_refuses_to_erase_published_history()
    {
        await using var s = await TemplateScenario(completedFiscal: true);
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var migrator = db.GetService<IMigrator>();
        var before = await db.Set<FiscalRoutine>().AsNoTracking().OrderBy(row => row.Id).ToArrayAsync();
        await migrator.MigrateAsync("AddRecordingRemovals");
        await migrator.MigrateAsync();
        var after = await db.Set<FiscalRoutine>().AsNoTracking().OrderBy(row => row.Id).ToArrayAsync();
        Assert.Equal(before.Select(row => (row.Id, row.GetChecklist(), row.CompletedSteps, row.WorkflowVersion, row.TotalSteps)),
            after.Select(row => (row.Id, row.GetChecklist(), row.CompletedSteps, row.WorkflowVersion, row.TotalSteps)));
        var catalog = scope.ServiceProvider.GetRequiredService<IFiscalTemplateCatalog>();
        await catalog.PublishAsync(s.AdminId, new(Guid.NewGuid(), 0, "Nome", "Fiscal", "Comércio",
            new(2027, 1, 1), FiscalChecklist.Default), default);
        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
        try
        {
            var refusal = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync("AddRecordingRemovals"));
            Assert.Equal("P0001", refusal.SqlState);
            Assert.Contains("preserve o histórico", refusal.MessageText);
            Assert.Single((await catalog.ListAsync(s.AdminId, 1, default)).Templates);
            Assert.Contains("20261118000300_AddFiscalTemplateCatalog", await db.Database.GetAppliedMigrationsAsync());
        }
        finally { await migrator.MigrateAsync(); }
        Assert.Equal(applied, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
    }

    private static Dictionary<string, string> TemplateFields(Guid id, int revision, string period) => new()
    {
        ["Input.TemplateId"] = id.ToString(), ["Input.ExpectedRevision"] = revision.ToString(),
        ["Input.Name"] = "Modelo fictício", ["Input.Service"] = "Fiscal", ["Input.Profile"] = "Comércio",
        ["Input.EffectiveFrom"] = period, ["Input.ReviewTitle"] = FiscalChecklist.DefaultReviewTitle,
        ["Input.PendingTitle"] = FiscalChecklist.DefaultPendingTitle, ["Input.ReleaseTitle"] = FiscalChecklist.DefaultReleaseTitle,
    };

    private static void Denied(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/account/access-denied", response.Headers.Location!.ToString());
    }
}
