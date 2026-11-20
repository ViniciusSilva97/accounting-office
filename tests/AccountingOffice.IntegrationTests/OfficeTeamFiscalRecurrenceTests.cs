using System.Net;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Clients;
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
    private static async Task<FiscalRecurrenceView> ReadRecurrenceAsync(OfficeScenario s, DateOnly? period = null,
        FiscalRecurrenceTemplateChoice? choice = null, int page = 1)
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IFiscalRecurrenceService>()
            .ReadAsync(s.AdminId, s.ClientId, period, choice, page, default);
    }

    private static async Task<FiscalRecurrenceView> ConfigureRecurrenceAsync(OfficeScenario s, DateOnly period,
        Guid responsibleId, Guid? family = null, bool enabled = true, string? reason = null)
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IFiscalRecurrenceService>();
        var view = await service.ReadAsync(s.AdminId, s.ClientId, period, new(family), 1, default);
        var draft = new FiscalRecurrenceDraft(view.Recurrence?.Version ?? 0, period, responsibleId, family, enabled, reason);
        await service.PreviewAsync(s.AdminId, s.ClientId, draft, default);
        await service.SaveAsync(s.AdminId, s.ClientId, draft, view.Model.Selection, default);
        return await service.ReadAsync(s.AdminId, s.ClientId, null, null, 1, default);
    }

    private static async Task<FiscalRecurrenceRun> ExecuteRecurrenceAsync(OfficeScenario s, FiscalRecurrenceView view)
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IFiscalRecurrenceService>()
            .ExecuteAsync(s.AdminId, s.ClientId, view.Recurrence!.Version, view.Period, view.Model.Selection, default);
    }

    [Fact]
    public async Task Fiscal_recurrence_http_preview_activation_execution_pause_resume_and_cursor_review_are_explicit()
    {
        await using var s = await TemplateScenario(completedFiscal: true);
        var path = $"/clients/{s.ClientId}/fiscal-recurrence";
        using var anonymous = Browser(s.Factory);
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync(path)).StatusCode);
        Denied(await s.Colleague.GetAsync(path));
        Assert.Contains(path, await s.Admin.GetStringAsync($"/clients/{s.ClientId}/fiscal-routine"));
        var response = await s.Admin.GetAsync(path);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var html = await response.Content.ReadAsStringAsync();
        var token = ExtractAntiforgeryToken(html);
        var fields = RecurrenceFields(token, 0, "2051-01", s.MemberId, true);
        fields["Input.Reason"] = "<script>ficticio</script>";
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Admin.PostAsync(path + "?handler=Save",
            new FormUrlEncodedContent(fields.Where(row => row.Key != "__RequestVerificationToken")))).StatusCode);
        var preview = await s.Admin.PostAsync(path + "?handler=Preview", new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var previewHtml = await preview.Content.ReadAsStringAsync();
        Assert.Contains("Confirmar configuração", WebUtility.HtmlDecode(previewHtml));
        Assert.DoesNotContain("<script>ficticio</script>", previewHtml);
        Assert.Null((await ReadRecurrenceAsync(s)).Recurrence);
        Assert.Equal(HttpStatusCode.Redirect, (await s.Admin.PostAsync(path + "?handler=Save", new FormUrlEncodedContent(fields))).StatusCode);
        var state = await ReadRecurrenceAsync(s);
        Assert.Equal(FiscalRecurrenceStatus.Active, state.Recurrence!.Status);
        Assert.Equal("Assisted", state.Recurrence.Mode);
        Assert.Equal(new DateOnly(2051, 1, 1), state.Recurrence.NextPeriod);
        var execution = RecurrenceExecutionFields(token, state);
        Assert.Equal(HttpStatusCode.Redirect, (await s.Admin.PostAsync(path + "?handler=Execute", new FormUrlEncodedContent(execution))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await s.Admin.PostAsync(path + "?handler=Execute", new FormUrlEncodedContent(execution))).StatusCode);
        state = await ReadRecurrenceAsync(s);
        var first = Assert.Single(state.Runs);
        Assert.Equal(FiscalRecurrenceOutcome.Created, first.Outcome);
        Assert.Equal(s.AdminId, first.ExecutedById);
        Assert.Equal(new DateOnly(2051, 2, 1), state.Recurrence!.NextPeriod);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var routine = await db.Set<FiscalRoutine>().AsNoTracking().SingleAsync(row => row.Id == first.RoutineId);
            Assert.Equal(s.MemberId, routine.AssigneeId);
            Assert.Null(routine.DueDate);
            Assert.Equal(0, routine.CompletedSteps);
            var old = await db.Set<FiscalRoutine>().AsNoTracking().SingleAsync(row => row.ClientId == s.ClientId
                && row.Period == new DateOnly(2026, 11, 1));
            Assert.True(old.IsComplete);
            Assert.Equal(new DateOnly(2000, 1, 1), old.DueDate);
        }
        var pause = new Dictionary<string, string> { ["__RequestVerificationToken"] = token, ["version"] = state.Recurrence.Version.ToString() };
        Assert.Equal(HttpStatusCode.Redirect, (await s.Admin.PostAsync(path + "?handler=Pause", new FormUrlEncodedContent(pause))).StatusCode);
        state = await ReadRecurrenceAsync(s);
        Assert.Equal(FiscalRecurrenceStatus.Paused, state.Recurrence!.Status);
        Assert.Equal(new DateOnly(2051, 2, 1), state.Recurrence.NextPeriod);
        Assert.DoesNotContain("Confirmar competência e registrar recibo", WebUtility.HtmlDecode(await s.Admin.GetStringAsync(path)));
        await Assert.ThrowsAsync<DomainConflictException>(() => ExecuteRecurrenceAsync(s, state));
        fields = RecurrenceFields(token, state.Recurrence.Version, "2051-02", s.MemberId, true);
        Assert.Equal(HttpStatusCode.OK, (await s.Admin.PostAsync(path + "?handler=Preview", new FormUrlEncodedContent(fields))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await s.Admin.PostAsync(path + "?handler=Save", new FormUrlEncodedContent(fields))).StatusCode);
        state = await ReadRecurrenceAsync(s);
        await ExecuteRecurrenceAsync(s, state);
        state = await ReadRecurrenceAsync(s);
        Assert.Equal(2, state.Runs.Count);
        Assert.Equal(new DateOnly(2051, 3, 1), state.Recurrence!.NextPeriod);
        fields = RecurrenceFields(token, state.Recurrence.Version, "2051-05", s.MemberId, true);
        var invalid = await s.Admin.PostAsync(path + "?handler=Preview", new FormUrlEncodedContent(fields));
        Assert.Contains("informe um motivo", WebUtility.HtmlDecode(await invalid.Content.ReadAsStringAsync()));
        fields["Input.Reason"] = "Competências intermediárias conferidas separadamente";
        Assert.Equal(HttpStatusCode.Redirect, (await s.Admin.PostAsync(path + "?handler=Save", new FormUrlEncodedContent(fields))).StatusCode);
        Assert.Equal(new DateOnly(2051, 5, 1), (await ReadRecurrenceAsync(s)).Recurrence!.NextPeriod);
        var overridden = WebUtility.HtmlDecode(await s.Admin.GetStringAsync(path + "?competencia=2051-07"));
        Assert.DoesNotContain("Confirmar competência e registrar recibo", overridden);
        Assert.Contains("Reabrir competência pendente", overridden);
    }

    [Fact]
    public async Task Fiscal_recurrence_records_business_blocks_and_requires_review_before_resuming()
    {
        await using var s = await TemplateScenario();
        var family = Guid.NewGuid();
        await using (var scope = s.Factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IFiscalTemplateCatalog>().PublishAsync(s.AdminId,
                SelectionDraft(family, 0, new(2052, 1, 1), "A"), default);
        var state = await ConfigureRecurrenceAsync(s, new(2052, 2, 1), s.MemberId, family);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IFiscalTemplateCatalog>().PublishAsync(s.AdminId,
                SelectionDraft(family, 1, new(2052, 2, 1), "B"), default);
        var blocked = await ExecuteRecurrenceAsync(s, state);
        Assert.Equal(FiscalRecurrenceFailure.ModelChanged, blocked.Failure);
        state = await ReadRecurrenceAsync(s);
        Assert.Equal(FiscalRecurrenceStatus.NeedsReview, state.Recurrence!.Status);
        Assert.Equal(new DateOnly(2052, 2, 1), state.Recurrence.NextPeriod);
        Assert.Null(blocked.RoutineId);
        state = await ConfigureRecurrenceAsync(s, state.Period, s.MemberId, family);
        Assert.Equal(FiscalRecurrenceOutcome.Created, (await ExecuteRecurrenceAsync(s, state)).Outcome);
        state = await ReadRecurrenceAsync(s);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var member = await db.TeamMembers.SingleAsync(row => row.Id == s.MemberId);
            db.Entry(member).Property(row => row.IsActive).CurrentValue = false;
            await db.SaveChangesAsync();
        }
        Assert.Equal(FiscalRecurrenceFailure.ResponsibleUnavailable, (await ExecuteRecurrenceAsync(s, state)).Failure);
        state = await ReadRecurrenceAsync(s);
        Assert.Equal(new DateOnly(2052, 3, 1), state.Recurrence!.NextPeriod);
        state = await ConfigureRecurrenceAsync(s, state.Period, s.AdminId, family);
        Assert.Equal(FiscalRecurrenceOutcome.Created, (await ExecuteRecurrenceAsync(s, state)).Outcome);
        state = await ReadRecurrenceAsync(s);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var service = services.GetRequiredService<IFiscalRecurrenceService>();
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => service.ReadAsync(s.MemberId, s.ClientId, null, null, 1, default));
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => service.PauseAsync(s.ContactId, s.ClientId, 1, default));
            await Assert.ThrowsAsync<DomainValidationException>(() => service.ExecuteAsync(s.AdminId, s.ClientId,
                state.Recurrence!.Version, state.Period, new(null, null), default));
            var db = services.GetRequiredService<AccountingOfficeDbContext>();
            var foreignId = await db.Clients.Where(row => row.LegalName == "Cliente externo da fixture").Select(row => row.Id).SingleAsync();
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => service.ReadAsync(s.AdminId, foreignId, null, null, 1, default));
            var client = await db.Clients.SingleAsync(row => row.Id == s.ClientId);
            db.Entry(client).Property(row => row.Status).CurrentValue = ClientStatus.Suspended;
            await db.SaveChangesAsync();
        }
        Assert.Equal(FiscalRecurrenceFailure.ClientUnavailable, (await ExecuteRecurrenceAsync(s, state)).Failure);
        state = await ReadRecurrenceAsync(s);
        Assert.Equal(new DateOnly(2052, 4, 1), state.Recurrence!.NextPeriod);
        Assert.Equal(5, state.Runs.Count);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            Assert.False(await db.Set<FiscalRoutine>().AnyAsync(row => row.Period == new DateOnly(2052, 4, 1)));
            Assert.Equal(2, await db.Set<FiscalRoutine>().CountAsync(row => row.Period.Year == 2052));
        }
    }

    [Fact]
    public async Task Fiscal_recurrence_concurrent_confirmation_and_manual_creation_preserve_existing_snapshots()
    {
        await using var s = await TemplateScenario(completedFiscal: true);
        var state = await ConfigureRecurrenceAsync(s, new(2026, 11, 1), s.AdminId);
        var oldRun = await ExecuteRecurrenceAsync(s, state);
        Assert.Equal(FiscalRecurrenceOutcome.Existing, oldRun.Outcome);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var old = await db.Set<FiscalRoutine>().SingleAsync(row => row.Id == oldRun.RoutineId);
            Assert.True(old.IsComplete);
            Assert.Equal(s.MemberId, old.AssigneeId);
            Assert.Equal(new DateOnly(2000, 1, 1), old.DueDate);
        }
        state = await ConfigureRecurrenceAsync(s, new(2053, 1, 1), s.AdminId, reason: "Preparação de competência futura");
        async Task Manual()
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>().StartAsync(s.MemberId, s.ClientId, state.Period, default);
        }
        var first = ExecuteRecurrenceAsync(s, state);
        var second = ExecuteRecurrenceAsync(s, state);
        await Task.WhenAll(first, second, Manual());
        var firstRun = await first;
        var secondRun = await second;
        Assert.Equal(firstRun.Id, secondRun.Id);
        var final = await ReadRecurrenceAsync(s);
        Assert.Equal(new DateOnly(2053, 2, 1), final.Recurrence!.NextPeriod);
        Assert.Equal(state.Recurrence!.Version + 1, final.Recurrence.Version);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var db = services.GetRequiredService<AccountingOfficeDbContext>();
            var routine = await db.Set<FiscalRoutine>().SingleAsync(row => row.ClientId == s.ClientId && row.Period == state.Period);
            Assert.Equal(firstRun.RoutineId, routine.Id);
            Assert.Equal(firstRun.Outcome == FiscalRecurrenceOutcome.Created ? s.AdminId : (Guid?)null, routine.AssigneeId);
            Assert.Single(await db.AuditEvents.Where(row => row.ObjectId == routine.Id && row.Action == "fiscal_routine.started").ToArrayAsync());
            await Assert.ThrowsAsync<DomainConflictException>(() => services.GetRequiredService<IFiscalRecurrenceService>()
                .PauseAsync(s.AdminId, s.ClientId, state.Recurrence.Version, default));
        }
    }

    private static Dictionary<string, string> RecurrenceFields(string token, int version, string period, Guid responsible, bool active) => new()
    {
        ["__RequestVerificationToken"] = token, ["Input.ExpectedVersion"] = version.ToString(), ["Input.Period"] = period,
        ["Input.ResponsibleId"] = responsible.ToString(), ["Input.TemplateId"] = "", ["Input.Enabled"] = active ? "true" : "false",
        ["TemplateRevisionId"] = "", ["ChecklistRevisionId"] = "",
    };
    private static Dictionary<string, string> RecurrenceExecutionFields(string token, FiscalRecurrenceView state) => new()
    {
        ["__RequestVerificationToken"] = token, ["version"] = state.Recurrence!.Version.ToString(),
        ["period"] = state.Period.ToString("yyyy-MM"), ["TemplateRevisionId"] = state.Model.Selection.TemplateRevisionId?.ToString() ?? "",
        ["ChecklistRevisionId"] = state.Model.Selection.ChecklistRevisionId?.ToString() ?? "",
    };
}
