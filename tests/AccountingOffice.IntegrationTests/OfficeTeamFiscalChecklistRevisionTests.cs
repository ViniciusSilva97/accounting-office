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
    [Fact]
    public async Task Checklist_revisions_are_serialized_and_new_routines_keep_their_origin()
    {
        await using var s = await OfficeScenario.CreateAsync(completedFiscal: true);
        const string path = "/clients/fiscal-routines/settings";
        Assert.Equal(HttpStatusCode.OK, (await s.Admin.GetAsync(path)).StatusCode);
        const string title = "Conferência <script>ficticia</script>";
        async Task Save(string text)
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IFiscalChecklistSettings>()
                .UpdateAsync(s.AdminId, new FiscalChecklist(text, "Pendências", "Liberação"), default);
        }
        // Independent contexts make the existing office advisory lock observable.
        await Task.WhenAll(Save(title), Save(title));
        Guid firstId;
        Guid routineId;
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var db = services.GetRequiredService<AccountingOfficeDbContext>();
            var revision = Assert.Single(await db.Set<FiscalChecklistRevision>().AsNoTracking().ToArrayAsync());
            firstId = revision.Id;
            Assert.Equal(1, revision.Revision);
            Assert.Equal(s.AdminId, revision.RecordedById);
            Assert.Equal(title, revision.ReviewTitle);
            var legacy = await db.Set<FiscalRoutine>().AsNoTracking().SingleAsync(row => row.ClientId == s.ClientId
                && row.Period == new DateOnly(2026, 11, 1));
            Assert.Null(legacy.ChecklistRevisionId);
            Assert.True(legacy.IsComplete);
            var routines = services.GetRequiredService<IFiscalRoutineService>();
            await routines.StartAsync(s.AdminId, s.ClientId, new DateOnly(2043, 1, 1), default);
            var overview = await routines.GetAsync(s.MemberId, s.ClientId, new DateOnly(2043, 1, 1), default);
            Assert.Equal(1, overview.ChecklistRevision);
            Assert.Equal(firstId, overview.Routine!.ChecklistRevisionId);
            routineId = overview.Routine.Id;
            Assert.Equal(title, overview.Routine.ReviewTitle);
            var office = await db.Offices.SingleAsync(row => row.Id == legacy.OfficeId);
            db.Entry(office).Property(row => row.Timezone).CurrentValue = "Pacific/Kiritimati";
            await db.SaveChangesAsync();
        }

        var html = await s.Admin.GetStringAsync(path);
        Assert.DoesNotContain("<script>ficticia</script>", html);
        Assert.Contains(title, WebUtility.HtmlDecode(html));
        Assert.Contains("Revisão 1", WebUtility.HtmlDecode(html));
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Admin.PostAsync(path, new FormUrlEncodedContent(
            new Dictionary<string, string> { ["Input.ReviewTitle"] = "Sem token" }))).StatusCode);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var settings = scope.ServiceProvider.GetRequiredService<IFiscalChecklistSettings>();
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => settings.ReadHistoryAsync(s.MemberId, default));
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => settings.UpdateAsync(s.MemberId,
                FiscalChecklist.Default, default));
            var history = await settings.ReadHistoryAsync(s.AdminId, default);
            var revision = Assert.Single(history.Revisions);
            Assert.Equal("Pacific/Kiritimati", history.TimeZone.Id);
            Assert.Contains(TimeZoneInfo.ConvertTime(revision.RecordedAt, history.TimeZone).ToString("dd/MM/yyyy HH:mm"), html);
        }

        await Task.WhenAll(Save("Conferência B"), Save("Conferência C"));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var db = services.GetRequiredService<AccountingOfficeDbContext>();
            var history = await services.GetRequiredService<IFiscalChecklistSettings>().ReadHistoryAsync(s.AdminId, default);
            Assert.Equal(new[] { 3, 2, 1 }, history.Revisions.Select(row => row.Revision));
            var routines = services.GetRequiredService<IFiscalRoutineService>();
            await routines.GenerateAsync(s.AdminId, new DateOnly(2043, 2, 1), [s.ClientId], default);
            var next = (await routines.GetAsync(s.AdminId, s.ClientId, new DateOnly(2043, 2, 1), default)).Routine!;
            Assert.Equal(history.Revisions[0].Id, next.ChecklistRevisionId);
            Assert.Equal(history.Revisions[0].Checklist, next.GetChecklist());
            var original = await db.Set<FiscalRoutine>().AsNoTracking().SingleAsync(row => row.Id == routineId);
            Assert.Equal(firstId, original.ChecklistRevisionId);
            Assert.Equal(title, original.ReviewTitle);
            Assert.Equal(3, await db.AuditEvents.CountAsync(row => row.Action == "office.fiscal_checklist_updated"));
            Assert.Contains(await db.AuditEvents.Where(row => row.Action == "office.fiscal_checklist_updated").ToArrayAsync(),
                row => row.MetadataJson.Contains(firstId.ToString(), StringComparison.Ordinal));
        }

        foreach (var mutation in new[] { "rewrite", "delete", "sync" })
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var revision = await db.Set<FiscalChecklistRevision>().SingleAsync(row => row.Id == firstId);
            if (mutation == "delete") db.Remove(revision);
            else db.Entry(revision).Property(row => row.ReviewTitle).CurrentValue = "Alteração proibida";
            if (mutation == "sync") Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
            else await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var routine = await db.Set<FiscalRoutine>().SingleAsync(row => row.Id == routineId);
            db.Entry(routine).Property(row => row.ChecklistRevisionId).CurrentValue = null;
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task Checklist_revision_history_is_bounded_and_scoped_to_active_administrators()
    {
        await using var s = await OfficeScenario.CreateAsync();
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<AccountingOfficeDbContext>();
        var settings = services.GetRequiredService<IFiscalChecklistSettings>();
        var foreign = await db.TeamMembers.SingleAsync(row => row.Email == "foreign@example.com");
        db.Entry(foreign).Property(row => row.IsActive).CurrentValue = true;
        await db.SaveChangesAsync();
        await settings.UpdateAsync(foreign.Id, new("Outro escritório", "Outro título", "Outra liberação"), default);
        for (var index = 1; index <= 21; index++)
            await settings.UpdateAsync(s.AdminId, new("Conferência " + index, "Pendências", "Liberação"), default);
        var history = await settings.ReadHistoryAsync(s.AdminId, default);
        Assert.Equal(20, history.Revisions.Count);
        Assert.Equal(21, history.Revisions[0].Revision);
        Assert.Equal(2, history.Revisions[^1].Revision);
        Assert.DoesNotContain(history.Revisions, row => row.Checklist.ReviewTitle == "Outro escritório");
        Assert.Single((await settings.ReadHistoryAsync(foreign.Id, default)).Revisions);
        var admin = await db.TeamMembers.SingleAsync(row => row.Id == s.AdminId);
        db.Entry(admin).Property(row => row.IsActive).CurrentValue = false;
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => settings.ReadHistoryAsync(s.AdminId, default));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => settings.UpdateAsync(s.AdminId,
            FiscalChecklist.Default, default));
    }
}
