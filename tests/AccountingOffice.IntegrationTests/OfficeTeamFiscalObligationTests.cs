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
    private static FiscalObligationDraft ObligationDraft(Guid? id = null, int version = 0) =>
        new(id ?? Guid.NewGuid(), version, new(2074, 1, 1), "Conferir obrigação fictícia", new(2074, 2, 10), null,
            "Referência fornecida pelo escritório", "Conferido pela equipe");
    private static async Task SaveObligation(OfficeScenario s, FiscalObligationDraft draft, Guid? actorId = null)
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IFiscalObligationService>().SaveAsync(actorId ?? s.AdminId, s.ClientId, draft, default);
    }
    private static async Task<FiscalObligationDetail> ReadObligation(OfficeScenario s, Guid id)
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IFiscalObligationService>().ReadAsync(s.AdminId, s.ClientId, id, default);
    }
    [Fact]
    public async Task Fiscal_obligation_http_create_edit_complete_reopen_and_cancel_preserve_audited_versions()
    {
        await using var s = await TemplateScenario();
        var path = $"/clients/{s.ClientId}/fiscal-obligations";
        using var anonymous = Browser(s.Factory);
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync(path)).StatusCode);
        Assert.Contains("Calendário de obrigações", WebUtility.HtmlDecode(await s.Admin.GetStringAsync($"/clients/{s.ClientId}")));
        var response = await s.Admin.GetAsync(path); Assert.True(response.Headers.CacheControl?.NoStore);
        var token = ExtractAntiforgeryToken(await response.Content.ReadAsStringAsync());
        var draft = ObligationDraft() with { Title = "<script>ficticio</script>", AssigneeId = s.MemberId };
        var fields = ObligationFields(token, draft);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Admin.PostAsync(path + "?handler=Save", new FormUrlEncodedContent(fields.Where(x => x.Key != "__RequestVerificationToken")))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await s.Admin.PostAsync(path + "?handler=Save", new FormUrlEncodedContent(fields))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await s.Admin.PostAsync(path + "?handler=Save", new FormUrlEncodedContent(fields))).StatusCode);
        var detailPath = path + "/" + draft.Id;
        var html = await s.Admin.GetStringAsync(detailPath);
        Assert.DoesNotContain("<script>ficticio</script>", html);
        var state = await ReadObligation(s, draft.Id); Assert.Single(state.History); Assert.Equal(1, state.Obligation!.Version);
        var changed = draft with { Version = 1, Title = "Obrigação conferida", DueDate = new(2074, 2, 12), Reason = "Prazo revisado" };
        Assert.Equal(HttpStatusCode.Redirect, (await s.Admin.PostAsync(detailPath + "?handler=Save", new FormUrlEncodedContent(ObligationFields(token, changed)))).StatusCode);
        state = await ReadObligation(s, draft.Id);
        Assert.Equal(2, state.Obligation!.Version); Assert.Equal(draft.Title, state.History[0].Change!.Before!.Title);
        async Task Change(int version, FiscalObligationStatus status, string reason)
        {
            Assert.Equal(HttpStatusCode.Redirect, (await s.Admin.PostAsync(detailPath + "?handler=Transition", new FormUrlEncodedContent(new Dictionary<string,string>
            { ["__RequestVerificationToken"] = token, ["version"] = version.ToString(), ["status"] = status.ToString(), ["reason"] = reason }))).StatusCode);
        }
        await Change(2, FiscalObligationStatus.Completed, "Comprovante informado");
        state = await ReadObligation(s, draft.Id); Assert.Equal(FiscalObligationStatus.Completed, state.Obligation!.Status);
        Assert.DoesNotContain("Salvar planejamento", await s.Admin.GetStringAsync(detailPath));
        await Change(3, FiscalObligationStatus.Pending, "Reabertura conferida");
        await Change(4, FiscalObligationStatus.Cancelled, "Cadastro duplicado conferido");
        state = await ReadObligation(s, draft.Id); Assert.Equal(5, state.History.Count); Assert.Equal(FiscalObligationStatus.Cancelled, state.Obligation!.Status);
        var all = await s.Admin.GetStringAsync($"/clients/fiscal-obligations?mes=2074-02&cliente={s.ClientId}&pendentes=false");
        Assert.Contains("Obrigação conferida", WebUtility.HtmlDecode(all));
        Assert.DoesNotContain("Obrigação conferida", WebUtility.HtmlDecode(await s.Admin.GetStringAsync($"/clients/fiscal-obligations?mes=2074-02&cliente={s.ClientId}")));
    }
    [Fact]
    public async Task Fiscal_obligation_concurrent_creation_and_stale_edits_do_not_duplicate_or_rewrite_history()
    {
        await using var s = await TemplateScenario(completedFiscal: true);
        var draft = ObligationDraft();
        await Task.WhenAll(SaveObligation(s, draft), SaveObligation(s, draft));
        Assert.Single((await ReadObligation(s, draft.Id)).History);
        async Task<bool> Compete(string title)
        {
            try { await SaveObligation(s, draft with { Version = 1, Title = title }); return true; }
            catch (DomainConflictException) { return false; }
        }
        var winners = await Task.WhenAll(Compete("Alteração A"), Compete("Alteração B"));
        Assert.Single(winners, x => x);
        var state = await ReadObligation(s, draft.Id);
        Assert.Equal(2, state.Obligation!.Version); Assert.Equal(2, state.History.Count);
        await Assert.ThrowsAsync<DomainConflictException>(() => SaveObligation(s, draft));
        await Assert.ThrowsAsync<DomainConflictException>(() => SaveObligation(s, draft with { Version = 2, Period = new(2074, 2, 1) }));
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var old = await db.Set<FiscalRoutine>().SingleAsync(x => x.ClientId == s.ClientId && x.Period == new DateOnly(2026, 11, 1));
        Assert.True(old.IsComplete); Assert.Equal(new DateOnly(2000, 1, 1), old.DueDate);
        Assert.Empty(await db.Set<FiscalRecurrence>().ToArrayAsync());
    }
    [Fact]
    public async Task Fiscal_obligation_calendar_paginates_and_uses_office_date_and_current_client_permissions()
    {
        await using var s = await TemplateScenario();
        s.Factory.Clock.FixedNow = new DateTimeOffset(2075, 4, 1, 1, 0, 0, TimeSpan.Zero);
        var draft = ObligationDraft() with { Period = new(2075, 2, 1), DueDate = new(2075, 3, 30), AssigneeId = s.MemberId };
        await SaveObligation(s, draft);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var client = await db.Clients.SingleAsync(x => x.Id == s.ClientId);
            for (var i = 0; i < 50; i++) db.Add(new FiscalObligation(Guid.NewGuid(), client.OfficeId, client.Id, s.AdminId,
                new(2075, 2, 1), "Item fictício " + i, new(2075, 3, 31), null, "Referência", s.Factory.Clock.UtcNow));
            await db.SaveChangesAsync();
        }
        await using var read = s.Factory.Services.CreateAsyncScope();
        var service = read.ServiceProvider.GetRequiredService<IFiscalObligationService>();
        var calendar = await service.CalendarAsync(s.MemberId, null, null, true, FiscalResponsibility.All, 1, default);
        Assert.Equal(new DateOnly(2075, 3, 1), calendar.Month); Assert.Equal(50, calendar.Rows.Count); Assert.True(calendar.HasNext);
        Assert.True(calendar.Rows[0].Overdue); Assert.Equal(new DateOnly(2075, 2, 1), calendar.Rows[0].Period);
        Assert.DoesNotContain(calendar.Rows.Skip(1), x => x.Overdue);
        Assert.Single((await service.CalendarAsync(s.MemberId, null, null, true, FiscalResponsibility.All, 2, default)).Rows);
        Assert.Single((await service.CalendarAsync(s.MemberId, null, null, true, FiscalResponsibility.Mine, 1, default)).Rows);
        Assert.Equal(50, (await service.CalendarAsync(s.MemberId, null, null, true, FiscalResponsibility.Unassigned, 1, default)).Rows.Count);
        var db2 = read.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var member = await db2.TeamMembers.SingleAsync(x => x.Id == s.MemberId);
        db2.Entry(member).Property(x => x.Role).CurrentValue = TeamRole.Viewer; await db2.SaveChangesAsync();
        Assert.False((await service.ReadAsync(s.MemberId, s.ClientId, draft.Id, default)).CanWrite);
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => service.SaveAsync(s.MemberId, s.ClientId, draft with { Version = 1 }, default));
        var assignment = await db2.ClientAssignments.SingleAsync(x => x.ClientId == s.ClientId && x.UserId == s.MemberId && x.RevokedAt == null);
        db2.Entry(assignment).Property(x => x.RevokedAt).CurrentValue = s.Factory.Clock.UtcNow; await db2.SaveChangesAsync();
        Assert.Empty((await service.CalendarAsync(s.MemberId, null, null, true, FiscalResponsibility.All, 1, default)).Rows);
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => service.ReadAsync(s.MemberId, s.ClientId, draft.Id, default));
    }
    private static Dictionary<string,string> ObligationFields(string token, FiscalObligationDraft d) => new()
    { ["__RequestVerificationToken"] = token, ["Input.Id"] = d.Id.ToString(), ["Input.Version"] = d.Version.ToString(),
        ["Input.Period"] = d.Period.ToString("yyyy-MM"), ["Input.Title"] = d.Title, ["Input.DueDate"] = d.DueDate.ToString("yyyy-MM-dd"),
        ["Input.AssigneeId"] = d.AssigneeId?.ToString() ?? "", ["Input.Reference"] = d.Reference ?? "", ["Input.Reason"] = d.Reason ?? "" };
}
