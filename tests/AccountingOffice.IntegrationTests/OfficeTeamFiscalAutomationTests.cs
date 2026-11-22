using System.Net;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using AccountingOffice.Infrastructure.Routines;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    private static FiscalAutomationProcessor Processor(OfficeScenario s, bool enabled = true) =>
        new(s.Factory.Services.GetRequiredService<IServiceScopeFactory>(), Options.Create(new FiscalAutomationOptions { Enabled = enabled }));
    private static async Task<FiscalAutomationView> ReadAutomation(OfficeScenario s, int page = 1)
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IFiscalAutomationService>().ReadAsync(s.AdminId, s.ClientId, page, default);
    }
    private static async Task<FiscalAutomationView> AuthorizeAutomation(OfficeScenario s, DateOnly period, int months = 0, Guid? family = null)
    {
        s.Factory.Clock.FixedNow = new DateTimeOffset(period.Year, period.Month, 1, 12, 0, 0, TimeSpan.Zero);
        await ConfigureRecurrenceAsync(s, period, s.MemberId, family);
        await ApproveAutomationAsync(s, await ReadApprovalAsync(s));
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IFiscalAutomationService>();
        var state = await service.ReadAsync(s.AdminId, s.ClientId, 1, default);
        var draft = AutomationDraft(state, months);
        await service.PreviewAsync(s.AdminId, s.ClientId, draft, default);
        await service.ActivateAsync(s.AdminId, s.ClientId, draft, state.Preparation.History[0].Id,
            state.Preparation.Configuration.Model.Selection, state.Preparation.Configuration.TimeZone.Id, true, default);
        return await ReadAutomation(s);
    }
    private static FiscalAutomationDraft AutomationDraft(FiscalAutomationView state, int months = 0) => new(
        state.Preparation.Configuration.Recurrence!.Version, state.Preparation.DecisionVersion, state.Policy?.Version ?? 0,
        1, 9, 0, months, "Autorização operacional fictícia");

    [Fact]
    public async Task Monthly_automation_http_requires_operational_consent_and_installation_opt_in()
    {
        await using var s = await TemplateScenario();
        var path = $"/clients/{s.ClientId}/fiscal-automation";
        using var anonymous = Browser(s.Factory);
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync(path)).StatusCode);
        Denied(await s.Colleague.GetAsync(path));
        await ConfigureRecurrenceAsync(s, new(2062, 1, 1), s.MemberId);
        await ApproveAutomationAsync(s, await ReadApprovalAsync(s));
        var response = await s.Admin.GetAsync(path);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var token = ExtractAntiforgeryToken(await response.Content.ReadAsStringAsync());
        var state = await ReadAutomation(s);
        Assert.Null(state.Policy);
        var fields = AutomationFields(token, state);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Admin.PostAsync(path + "?handler=Activate",
            new FormUrlEncodedContent(fields.Where(x => x.Key != "__RequestVerificationToken")))).StatusCode);
        fields["Input.Reason"] = "<script>ficticio</script>";
        var preview = await s.Admin.PostAsync(path + "?handler=Preview", new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var html = await preview.Content.ReadAsStringAsync();
        Assert.Contains("Autorizar execução mensal", WebUtility.HtmlDecode(html));
        Assert.DoesNotContain("<script>ficticio</script>", html);
        Assert.Null((await ReadAutomation(s)).Policy);
        fields["Confirmed"] = "false";
        Assert.Contains("Confirme expressamente", WebUtility.HtmlDecode(await (await s.Admin.PostAsync(path + "?handler=Activate", new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync()));
        Assert.Null((await ReadAutomation(s)).Policy);
        fields["Confirmed"] = "true";
        Assert.Equal(HttpStatusCode.Redirect, (await s.Admin.PostAsync(path + "?handler=Activate", new FormUrlEncodedContent(fields))).StatusCode);
        state = await ReadAutomation(s);
        Assert.False(state.ProcessorEnabled);
        Assert.False(await Processor(s, false).ProcessAsync(state.Policy!.Id, default));
        Assert.Empty(await Processor(s, false).ListCandidatesAsync(default));
        Assert.Empty(state.Runs);
        Assert.Equal(FiscalAutomationStatus.Active, state.Policy.Status);
        Assert.Equal(HttpStatusCode.Redirect, (await s.Admin.PostAsync(path + "?handler=Pause", new FormUrlEncodedContent(new Dictionary<string,string>
            { ["__RequestVerificationToken"] = token, ["version"] = state.Policy.Version.ToString() }))).StatusCode);
        Assert.Equal(FiscalAutomationStatus.Paused, (await ReadAutomation(s)).Policy!.Status);
    }
    [Fact]
    public async Task Monthly_automation_two_processors_and_manual_opening_advance_once_with_system_authorship()
    {
        await using var s = await TemplateScenario();
        var state = await AuthorizeAutomation(s, new(2062, 1, 1));
        var p1 = Processor(s); var p2 = Processor(s);
        Assert.Contains(state.Policy!.Id, await p1.ListCandidatesAsync(default));
        async Task Manual()
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>().StartAsync(s.AdminId, s.ClientId, new(2062, 1, 1), default);
        }
        await Task.WhenAll(p1.ProcessAsync(state.Policy.Id, default), p2.ProcessAsync(state.Policy.Id, default), Manual());
        state = await ReadAutomation(s);
        var run = Assert.Single(state.Runs);
        Assert.Equal(FiscalAutomationRun.ExecutorName, run.Executor);
        Assert.Equal(new DateOnly(2062, 2, 1), state.Preparation.Configuration.Recurrence!.NextPeriod);
        Assert.True(state.Preparation.Configuration.Recurrence.LastChangeWasAutomatic);
        Assert.Equal("Assisted", state.Preparation.Configuration.Recurrence.Mode);
        Assert.Empty(state.Preparation.Configuration.Runs);
        Assert.False(await p1.ProcessAsync(state.Policy!.Id, default));
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        Assert.Single(await db.Set<FiscalRoutine>().Where(x => x.ClientId == s.ClientId && x.Period == new DateOnly(2062, 1, 1)).ToArrayAsync());
        var history = await scope.ServiceProvider.GetRequiredService<IFiscalRoutineHistoryQuery>().ReadAsync(s.AdminId, s.ClientId, new(2062, 1, 1), default);
        Assert.Contains(history.Entries, x => x.ActorName == "Sistema · automação mensal");
        Assert.DoesNotContain(await db.AuditEvents.Where(x => x.ObjectId == run.RoutineId).ToArrayAsync(), x => x.Action == "fiscal_routine.planned");
        s.Factory.Clock.FixedNow = new DateTimeOffset(2062, 2, 1, 12, 0, 0, TimeSpan.Zero);
        Assert.True(await p1.ProcessAsync(state.Policy.Id, default));
        Assert.Equal(2, (await ReadAutomation(s)).Runs.Count);
    }
    [Theory]
    [InlineData("responsible", FiscalAutomationFailure.ResponsibleUnavailable)]
    [InlineData("client", FiscalAutomationFailure.ClientUnavailable)]
    [InlineData("timezone", FiscalAutomationFailure.TimezoneChanged)]
    [InlineData("source", FiscalAutomationFailure.SourceChanged)]
    [InlineData("preparation", FiscalAutomationFailure.PreparationChanged)]
    [InlineData("configuration", FiscalAutomationFailure.ConfigurationChanged)]
    [InlineData("backlog", FiscalAutomationFailure.BacklogExceeded)]
    public async Task Monthly_automation_business_blocks_do_not_advance_or_create(string kind, FiscalAutomationFailure expected)
    {
        await using var s = await TemplateScenario();
        var state = await AuthorizeAutomation(s, new(2063, 1, 1));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            if (kind == "responsible") { var member = await db.TeamMembers.SingleAsync(x => x.Id == s.MemberId); db.Entry(member).Property(x => x.IsActive).CurrentValue = false; }
            if (kind == "client") { var client = await db.Clients.SingleAsync(x => x.Id == s.ClientId); db.Entry(client).Property(x => x.Status).CurrentValue = ClientStatus.Suspended; }
            if (kind == "timezone") { var office = await db.Offices.SingleAsync(x => x.Id == state.Policy!.OfficeId); db.Entry(office).Property(x => x.Timezone).CurrentValue = "UTC"; }
            await db.SaveChangesAsync();
            if (kind == "source") await scope.ServiceProvider.GetRequiredService<IFiscalChecklistSettings>().UpdateAsync(s.AdminId, new("Outro", "Pendências", "Liberar"), default);
            if (kind == "preparation") await scope.ServiceProvider.GetRequiredService<IFiscalAutomationApprovalService>().RevokeAsync(s.AdminId, s.ClientId, state.Preparation.DecisionVersion, "Revogar", default);
            if (kind == "configuration") await scope.ServiceProvider.GetRequiredService<IFiscalRecurrenceService>().PauseAsync(s.AdminId, s.ClientId, state.Preparation.Configuration.Recurrence!.Version, default);
        }
        if (kind == "backlog") s.Factory.Clock.FixedNow = new DateTimeOffset(2063, 4, 1, 12, 0, 0, TimeSpan.Zero);
        await Processor(s).ProcessAsync(state.Policy!.Id, default);
        state = await ReadAutomation(s);
        Assert.Equal(FiscalAutomationStatus.NeedsReview, state.Policy!.Status);
        Assert.Equal(expected, Assert.Single(state.Runs).Failure);
        Assert.Equal(new DateOnly(2063, 1, 1), state.Preparation.Configuration.Recurrence!.NextPeriod);
        await using var verify = s.Factory.Services.CreateAsyncScope();
        Assert.False(await verify.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>().Set<FiscalRoutine>().AnyAsync(x => x.Period == new DateOnly(2063, 1, 1)));
    }
    private static Dictionary<string,string> AutomationFields(string token, FiscalAutomationView state) => new()
    {
        ["__RequestVerificationToken"] = token, ["Input.RuleVersion"] = state.Preparation.Configuration.Recurrence!.Version.ToString(),
        ["Input.PreparationVersion"] = state.Preparation.DecisionVersion.ToString(), ["Input.PolicyVersion"] = (state.Policy?.Version ?? 0).ToString(),
        ["Input.Day"] = "1", ["Input.Hour"] = "9", ["Input.Minute"] = "0", ["Input.MaximumOverdueMonths"] = "0", ["Input.Reason"] = "Autorizado",
        ["PreparationId"] = state.Preparation.History[0].Id.ToString(), ["TemplateRevisionId"] = state.Preparation.Configuration.Model.Selection.TemplateRevisionId?.ToString() ?? "",
        ["ChecklistRevisionId"] = state.Preparation.Configuration.Model.Selection.ChecklistRevisionId?.ToString() ?? "", ["Timezone"] = state.Preparation.Configuration.TimeZone.Id,
        ["Confirmed"] = "true",
    };
}
