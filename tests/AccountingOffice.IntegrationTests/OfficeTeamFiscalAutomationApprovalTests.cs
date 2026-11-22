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
    private static async Task<FiscalAutomationApprovalView> ReadApprovalAsync(OfficeScenario s, int page = 1)
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IFiscalAutomationApprovalService>()
            .ReadAsync(s.AdminId, s.ClientId, page, default);
    }

    private static async Task ApproveAutomationAsync(OfficeScenario s, FiscalAutomationApprovalView view,
        string reason = "Conferência da configuração")
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IFiscalAutomationApprovalService>().ApproveAsync(s.AdminId,
            s.ClientId, view.Configuration.Recurrence!.Version, view.DecisionVersion, view.Configuration.Model.Selection,
            view.Configuration.TimeZone.Id, reason, true, default);
    }

    [Fact]
    public async Task Automation_approval_http_requires_separate_confirmation_and_preserves_assisted_configuration()
    {
        await using var s = await TemplateScenario();
        var path = $"/clients/{s.ClientId}/fiscal-automation-approval";
        using var anonymous = Browser(s.Factory);
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync(path)).StatusCode);
        Denied(await s.Colleague.GetAsync(path));
        var empty = await s.Admin.GetStringAsync(path);
        Assert.Contains("Configure a recorrência assistida", WebUtility.HtmlDecode(empty));
        Assert.Equal(0, (await ReadApprovalAsync(s)).DecisionVersion);
        var recurrence = await ConfigureRecurrenceAsync(s, new(2057, 1, 1), s.MemberId);
        Assert.Contains(path, await s.Admin.GetStringAsync($"/clients/{s.ClientId}/fiscal-recurrence"));
        var response = await s.Admin.GetAsync(path);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var token = ExtractAntiforgeryToken(await response.Content.ReadAsStringAsync());
        var state = await ReadApprovalAsync(s);
        Assert.False(state.MatchesCurrentConfiguration);
        var fields = ApprovalFields(token, state);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Admin.PostAsync(path + "?handler=Approve",
            new FormUrlEncodedContent(fields.Where(row => row.Key != "__RequestVerificationToken")))).StatusCode);
        fields["Reason"] = "<script>ficticio</script>";
        var preview = await s.Admin.PostAsync(path + "?handler=Preview", new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var html = await preview.Content.ReadAsStringAsync();
        Assert.Contains("Registrar aprovação preparada", WebUtility.HtmlDecode(html));
        Assert.DoesNotContain("<script>ficticio</script>", html);
        Assert.Empty((await ReadApprovalAsync(s)).History);
        fields["Confirmed"] = "false";
        var missing = await s.Admin.PostAsync(path + "?handler=Approve", new FormUrlEncodedContent(fields));
        Assert.Contains("Confirme expressamente", WebUtility.HtmlDecode(await missing.Content.ReadAsStringAsync()));
        Assert.Empty((await ReadApprovalAsync(s)).History);
        fields["Confirmed"] = "true";
        Assert.Equal(HttpStatusCode.Redirect, (await s.Admin.PostAsync(path + "?handler=Approve", new FormUrlEncodedContent(fields))).StatusCode);
        // Same stale confirmation cannot append another approval.
        Assert.Equal(HttpStatusCode.Redirect, (await s.Admin.PostAsync(path + "?handler=Approve", new FormUrlEncodedContent(fields))).StatusCode);
        state = await ReadApprovalAsync(s);
        Assert.True(state.MatchesCurrentConfiguration);
        Assert.Equal(s.AdminId, Assert.Single(state.History).ActorId);
        Assert.Equal(recurrence.Recurrence!.Version, state.Configuration.Recurrence!.Version);
        Assert.Equal(recurrence.Period, state.Configuration.Period);
        Assert.Empty(state.Configuration.Runs);
        Assert.Contains("Processador automático ainda não disponível", WebUtility.HtmlDecode(await s.Admin.GetStringAsync(path)));
        fields = ApprovalFields(token, state);
        fields["Reason"] = "Revogação solicitada";
        Assert.Equal(HttpStatusCode.Redirect, (await s.Admin.PostAsync(path + "?handler=Revoke", new FormUrlEncodedContent(fields))).StatusCode);
        state = await ReadApprovalAsync(s);
        Assert.False(state.MatchesCurrentConfiguration);
        Assert.Equal(FiscalAutomationDecision.Revoked, state.History[0].Decision);
        Assert.Equal(2, state.History.Count);
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        Assert.Equal(2, await db.AuditEvents.CountAsync(row => row.Action == "fiscal_automation.approval_reviewed"));
        Assert.False(await db.Set<FiscalRoutine>().AnyAsync(row => row.Period == recurrence.Period));
    }

    [Fact]
    public async Task Automation_approval_revalidates_revision_timezone_responsible_and_is_stale_after_assisted_changes()
    {
        await using var s = await TemplateScenario();
        var family = Guid.NewGuid();
        await using (var scope = s.Factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IFiscalTemplateCatalog>()
                .PublishAsync(s.AdminId, SelectionDraft(family, 0, new(2058, 1, 1), "A"), default);
        await ConfigureRecurrenceAsync(s, new(2058, 2, 1), s.MemberId, family);
        var state = await ReadApprovalAsync(s);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IFiscalAutomationApprovalService>();
            var v = state.Configuration.Recurrence!.Version;
            await Assert.ThrowsAsync<DomainValidationException>(() => service.PreviewAsync(s.AdminId, s.ClientId, v, 0, "", default));
            await Assert.ThrowsAsync<DomainConflictException>(() => service.ApproveAsync(s.AdminId, s.ClientId, v, 0,
                new(null, null), state.Configuration.TimeZone.Id, "Conferência", true, default));
            await Assert.ThrowsAsync<DomainConflictException>(() => service.ApproveAsync(s.AdminId, s.ClientId, v, 0,
                state.Configuration.Model.Selection, "UTC", "Conferência", true, default));
            await service.PreviewAsync(s.AdminId, s.ClientId, v, 0, "Conferência", default);
            await scope.ServiceProvider.GetRequiredService<IFiscalTemplateCatalog>()
                .PublishAsync(s.AdminId, SelectionDraft(family, 1, new(2058, 2, 1), "B"), default);
        }
        await Assert.ThrowsAsync<DomainConflictException>(() => ApproveAutomationAsync(s, state));
        Assert.Empty((await ReadApprovalAsync(s)).History);
        state = await ReadApprovalAsync(s);
        await ApproveAutomationAsync(s, state);
        state = await ReadApprovalAsync(s);
        var original = Assert.Single(state.History);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var office = await db.Offices.SingleAsync(row => row.Id == state.Configuration.Recurrence!.OfficeId);
            db.Entry(office).Property(row => row.Timezone).CurrentValue = "Pacific/Kiritimati";
            await db.SaveChangesAsync();
        }
        Assert.False((await ReadApprovalAsync(s)).MatchesCurrentConfiguration);
        state = await ReadApprovalAsync(s);
        await ApproveAutomationAsync(s, state);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var member = await db.TeamMembers.SingleAsync(row => row.Id == s.MemberId);
            db.Entry(member).Property(row => row.IsActive).CurrentValue = false;
            await db.SaveChangesAsync();
        }
        Assert.Contains("Responsável indisponível", (await ReadApprovalAsync(s)).ReviewMessage);
        await Assert.ThrowsAsync<DomainValidationException>(async () => await ApproveAutomationAsync(s, await ReadApprovalAsync(s)));
        var updated = await ConfigureRecurrenceAsync(s, new(2058, 2, 1), s.AdminId, family);
        state = await ReadApprovalAsync(s);
        Assert.False(state.MatchesCurrentConfiguration);
        await ApproveAutomationAsync(s, state);
        await ExecuteRecurrenceAsync(s, updated);
        state = await ReadApprovalAsync(s);
        Assert.False(state.MatchesCurrentConfiguration);
        Assert.Equal(new DateOnly(2058, 3, 1), state.Configuration.Period);
        Assert.Equal(original.Id, state.History[^1].Id);
        Assert.Equal(new DateOnly(2058, 2, 1), state.History[^1].FirstPeriod);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IFiscalRecurrenceService>()
                .PauseAsync(s.AdminId, s.ClientId, state.Configuration.Recurrence!.Version, default);
            // Revocation refers to original decision, not the changed assisted cursor.
            await scope.ServiceProvider.GetRequiredService<IFiscalAutomationApprovalService>()
                .RevokeAsync(s.AdminId, s.ClientId, state.DecisionVersion, "Revogar após pausa", default);
        }
        var revoked = (await ReadApprovalAsync(s)).History[0];
        Assert.Equal(new DateOnly(2058, 2, 1), revoked.FirstPeriod);
    }

    [Fact]
    public async Task Automation_approval_serializes_competing_decisions_and_history_pagination_ignores_clock_ties()
    {
        await using var s = await TemplateScenario();
        await ConfigureRecurrenceAsync(s, new(2059, 1, 1), s.AdminId);
        var state = await ReadApprovalAsync(s);
        async Task<bool> Compete()
        {
            try { await ApproveAutomationAsync(s, state); return true; }
            catch (DomainConflictException) { return false; }
        }
        var results = await Task.WhenAll(Compete(), Compete());
        Assert.Single(results, x => x);
        Assert.Single((await ReadApprovalAsync(s)).History);
        for (var i = 1; i < 21; i++) await ApproveAutomationAsync(s, await ReadApprovalAsync(s));
        state = await ReadApprovalAsync(s);
        Assert.Equal(21, state.DecisionVersion);
        Assert.True(state.HasNext);
        Assert.Equal(20, state.History.Count);
        var last = await ReadApprovalAsync(s, 2);
        Assert.False(last.HasNext);
        Assert.Equal(1, Assert.Single(last.History).Sequence);
        Assert.True(last.MatchesCurrentConfiguration);
        await Assert.ThrowsAsync<DomainValidationException>(() => ReadApprovalAsync(s, 0));
        await Assert.ThrowsAsync<DomainValidationException>(() => ReadApprovalAsync(s, 10001));
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IFiscalAutomationApprovalService>();
        await Assert.ThrowsAsync<DomainConflictException>(() => service.RevokeAsync(s.AdminId, s.ClientId, 1, "Antiga", default));
        await service.RevokeAsync(s.AdminId, s.ClientId, 21, "Revogar", default);
        await Assert.ThrowsAsync<DomainConflictException>(() => service.RevokeAsync(s.AdminId, s.ClientId, 22, "Repetida", default));
    }

    [Fact]
    public async Task Automation_approval_scope_and_current_permissions_are_enforced_without_side_effects()
    {
        await using var s = await TemplateScenario();
        await ConfigureRecurrenceAsync(s, new(2060, 1, 1), s.MemberId, enabled: false);
        var state = await ReadApprovalAsync(s);
        await Assert.ThrowsAsync<DomainValidationException>(() => ApproveAutomationAsync(s, state));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IFiscalAutomationApprovalService>();
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var foreign = await db.Clients.Where(row => row.LegalName == "Cliente externo da fixture").Select(row => row.Id).SingleAsync();
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => service.ReadAsync(s.AdminId, foreign, 1, default));
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => service.ReadAsync(s.MemberId, s.ClientId, 1, default));
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => service.RevokeAsync(s.ContactId, s.ClientId, 0, "Teste", default));
        }
        await ConfigureRecurrenceAsync(s, new(2060, 1, 1), s.AdminId);
        state = await ReadApprovalAsync(s);
        await ApproveAutomationAsync(s, state);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var client = await db.Clients.SingleAsync(row => row.Id == s.ClientId);
            db.Entry(client).Property(row => row.Status).CurrentValue = ClientStatus.Suspended;
            await db.SaveChangesAsync();
        }
        Assert.Contains("Cliente indisponível", (await ReadApprovalAsync(s)).ReviewMessage);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var client = await db.Clients.SingleAsync(row => row.Id == s.ClientId);
            db.Entry(client).Property(row => row.Status).CurrentValue = ClientStatus.Active;
            var actor = await db.TeamMembers.SingleAsync(row => row.Id == s.AdminId);
            db.Entry(actor).Property(row => row.Role).CurrentValue = TeamRole.Accountant;
            await db.SaveChangesAsync();
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => ReadApprovalAsync(s));
            Assert.Single(await db.Set<FiscalAutomationApproval>().AsNoTracking().ToArrayAsync());
            Assert.Empty(await db.Set<FiscalRecurrenceRun>().AsNoTracking().ToArrayAsync());
        }
    }

    private static Dictionary<string, string> ApprovalFields(string token, FiscalAutomationApprovalView state) => new()
    {
        ["__RequestVerificationToken"] = token, ["RuleVersion"] = state.Configuration.Recurrence!.Version.ToString(),
        ["DecisionVersion"] = state.DecisionVersion.ToString(), ["Reason"] = "Conferência", ["Confirmed"] = "true",
        ["TemplateRevisionId"] = state.Configuration.Model.Selection.TemplateRevisionId?.ToString() ?? "",
        ["ChecklistRevisionId"] = state.Configuration.Model.Selection.ChecklistRevisionId?.ToString() ?? "",
        ["Timezone"] = state.Configuration.TimeZone.Id,
    };
}
