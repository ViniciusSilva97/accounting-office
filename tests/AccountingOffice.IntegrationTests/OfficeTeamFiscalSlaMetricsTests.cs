using System.Globalization;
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
    private static async Task ConfigureMetricSla(OfficeScenario s, Guid client, FiscalSlaStatus status,
        DateOnly? period = null, Guid? actor = null)
    {
        var month = period ?? MetricsMonth; var actorId = actor ?? s.AdminId;
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var routines = scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>();
        var sla = scope.ServiceProvider.GetRequiredService<IFiscalRoutineSlaService>();
        await routines.StartAsync(actorId, client, month, default);
        var detail = await sla.ReadSlaAsync(actorId, client, month, default);
        var due = s.Factory.Clock.UtcNow.AddHours(status is FiscalSlaStatus.Overdue or FiscalSlaStatus.Breached ? -2 : 2);
        var local = TimeZoneInfo.ConvertTime(due, detail.TimeZone).ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);
        await sla.PlanSlaAsync(actorId, client, month, 0, local, detail.CurrentTimezoneId, "Compromisso fictício do indicador", default);
        if (status == FiscalSlaStatus.Cancelled)
            await sla.CancelSlaAsync(actorId, client, month, 1, "Dispensa fictícia", default);
        if (status is FiscalSlaStatus.Met or FiscalSlaStatus.Breached)
            for (var i = 0; i < 3; i++) await routines.CompleteAsync(actorId, client, month, (FiscalRoutineStep)i, default);
    }
    private static async Task<Guid> SlaMetric(OfficeScenario s, int number, FiscalSlaStatus status,
        Guid? assignee = null, DateOnly? period = null)
    {
        var id = await MetricClient(s, number, period ?? MetricsMonth, assignee: assignee);
        await ConfigureMetricSla(s, id, status, period); return id;
    }

    [Fact]
    public async Task Fiscal_sla_metrics_partition_started_routines_and_use_only_terminal_results_in_the_rate()
    {
        await using var s = await MetricsScenario(); s.Factory.Clock.FixedNow = new DateTimeOffset(2076,3,20,17,0,0,TimeSpan.Zero);
        await SlaMetric(s,1,FiscalSlaStatus.Tracking); await SlaMetric(s,2,FiscalSlaStatus.Tracking);
        await SlaMetric(s,3,FiscalSlaStatus.Overdue); await SlaMetric(s,4,FiscalSlaStatus.Met);
        await SlaMetric(s,5,FiscalSlaStatus.Met); await SlaMetric(s,6,FiscalSlaStatus.Breached);
        await SlaMetric(s,7,FiscalSlaStatus.Cancelled);
        await MetricClient(s,8,MetricsMonth,3); // Historical completed routine without a commitment/result.
        await SlaMetric(s,9,FiscalSlaStatus.Met,period:MetricsMonth.AddMonths(1));
        var result = await Metrics(s); var sla = result.Sla;
        Assert.Equal(new FiscalSlaMetrics(1,2,1,2,1,1),sla);
        Assert.Equal(7,sla.WithSla); Assert.Equal(3,sla.WithResult); Assert.Equal(200m/3,sla.CompliancePercent);
        Assert.Equal(result.Totals.Started,sla.WithoutSla+sla.WithSla); Assert.Equal(2,result.Totals.NotStarted);
    }

    [Fact]
    public async Task Fiscal_sla_metrics_exact_inclusive_instant_matches_detail_after_utc_midnight_and_at_submicrosecond_precision()
    {
        await using var s = await MetricsScenario(); await DependencyRoutine(s,MetricsMonth);
        var due = new DateTimeOffset(2076,4,1,0,0,0,TimeSpan.Zero); s.Factory.Clock.FixedNow = due;
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var sla = scope.ServiceProvider.GetRequiredService<IFiscalRoutineSlaService>();
        await sla.PlanSlaAsync(s.AdminId,s.ClientId,MetricsMonth,0,"2076-03-31T21:00","America/Sao_Paulo","Prazo exato",default);
        await scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>().PlanAsync(s.AdminId,s.ClientId,MetricsMonth,null,new(2076,4,1),default);
        var query = scope.ServiceProvider.GetRequiredService<IFiscalMetricsQuery>();
        var result = await query.ReadAsync(s.AdminId,null,1,default);
        Assert.Equal(MetricsMonth,result.Period); Assert.Equal(new DateOnly(2076,3,31),result.Today);
        Assert.Equal(1,result.Sla.Tracking); Assert.Equal(0,result.Sla.Overdue);
        s.Factory.Clock.FixedNow = due.AddTicks(1);
        result = await query.ReadAsync(s.AdminId,null,1,default);
        Assert.Equal(1,result.Sla.Overdue); Assert.Equal(0,result.Sla.Tracking); Assert.Equal(0,result.Totals.Overdue);
        Assert.Equal(s.Factory.Clock.UtcNow,result.SampledAt);
        Assert.Equal(FiscalSlaStatus.Overdue,(await sla.ReadSlaAsync(s.AdminId,s.ClientId,MetricsMonth,default)).Status);
        s.Factory.Clock.FixedNow = due.AddTicks(-1);
        Assert.Equal(1,(await query.ReadAsync(s.AdminId,null,1,default)).Sla.Tracking);
    }

    [Fact]
    public async Task Fiscal_sla_metrics_scope_viewer_revocation_and_foreign_office_do_not_leak_summaries()
    {
        await using var s = await MetricsScenario(); await ConfigureMetricSla(s,s.ClientId,FiscalSlaStatus.Tracking);
        await SlaMetric(s,1,FiscalSlaStatus.Met);
        Assert.Equal(2,(await Metrics(s)).Sla.WithSla); Assert.Equal(1,(await Metrics(s,s.MemberId)).Sla.WithSla);
        await using var read = s.Factory.Services.CreateAsyncScope(); var db = read.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        await db.TeamMembers.SingleAsync(x=>x.Id==s.MemberId);
        var query = read.ServiceProvider.GetRequiredService<IFiscalMetricsQuery>();
        await using(var update=s.Factory.Services.CreateAsyncScope())
        {
            var write=update.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var member=await write.TeamMembers.SingleAsync(x=>x.Id==s.MemberId); write.Entry(member).Property(x=>x.Role).CurrentValue=TeamRole.Viewer;
            await write.SaveChangesAsync();
        }
        Assert.Equal(1,(await query.ReadAsync(s.MemberId,MetricsMonth,1,default)).Sla.Tracking);
        await using(var update=s.Factory.Services.CreateAsyncScope())
        {
            var write=update.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var assignment=await write.ClientAssignments.SingleAsync(x=>x.ClientId==s.ClientId && x.UserId==s.MemberId && x.RevokedAt==null);
            write.Entry(assignment).Property(x=>x.RevokedAt).CurrentValue=DateTimeOffset.UtcNow; await write.SaveChangesAsync();
        }
        var empty=await query.ReadAsync(s.MemberId,MetricsMonth,1,default);
        Assert.Equal(0,empty.Sla.WithSla); Assert.Null(empty.Sla.CompliancePercent);
        await Assert.ThrowsAsync<DomainAuthorizationException>(()=>query.ReadAsync(s.ContactId,MetricsMonth,1,default));
        var foreign=await db.TeamMembers.SingleAsync(x=>x.Email=="foreign@example.com"); db.Entry(foreign).Property(x=>x.IsActive).CurrentValue=true; await db.SaveChangesAsync();
        var other=await db.Clients.Where(x=>x.OfficeId==foreign.OfficeId).Select(x=>x.Id).SingleAsync();
        await ConfigureMetricSla(s,other,FiscalSlaStatus.Breached,actor:foreign.Id);
        Assert.Equal(0,(await Metrics(s)).Sla.Breached); Assert.Equal(1,(await Metrics(s,foreign.Id)).Sla.Breached);
    }

    [Fact]
    public async Task Fiscal_sla_metrics_global_rate_does_not_change_with_responsibility_pagination()
    {
        await using var s=await MetricsScenario(); var ids=new List<Guid>();
        await using(var scope=s.Factory.Services.CreateAsyncScope())
        {
            var db=scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var office=await db.TeamMembers.Where(x=>x.Id==s.AdminId).Select(x=>x.OfficeId).SingleAsync();
            for(var i=0;i<51;i++) { var member=new TeamMember(office,$"sla-stat-{i}@example.com",$"SLA {i:D2}",TeamRole.Analyst,DateTimeOffset.UtcNow); db.Add(member); ids.Add(member.Id); }
            await db.SaveChangesAsync();
        }
        for(var i=0;i<51;i++) await SlaMetric(s,i+1,i==50?FiscalSlaStatus.Breached:FiscalSlaStatus.Tracking,ids[i]);
        var first=await Metrics(s); var next=await Metrics(s,page:2);
        Assert.Equal(50,first.Rows.Count); Assert.Single(next.Rows);
        Assert.Equal(first.Sla,next.Sla); Assert.Equal(50,first.Sla.Tracking); Assert.Equal(1,first.Sla.Breached);
        Assert.Equal(0m,first.Sla.CompliancePercent); Assert.Equal(1,first.Sla.WithResult);
    }

    [Fact]
    public async Task Fiscal_sla_metrics_http_empty_and_nonempty_bases_are_explicit_and_never_write_data()
    {
        await using var s=await MetricsScenario(); const string path="/clients/fiscal-routines/metrics?competencia=2076-03";
        Assert.Contains("Sem SLAs encerrados com resultado",await s.Admin.GetStringAsync(path));
        await SlaMetric(s,1,FiscalSlaStatus.Tracking); await SlaMetric(s,2,FiscalSlaStatus.Met); await SlaMetric(s,3,FiscalSlaStatus.Breached);
        await using var scope=s.Factory.Services.CreateAsyncScope(); var db=scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var before=await db.Set<FiscalRoutineSla>().AsNoTracking().OrderBy(x=>x.Id).Select(x=>new{x.Id,x.Version,x.DueAt,x.ReleasedAt,x.IsCancelled}).ToArrayAsync();
        var audit=await db.AuditEvents.CountAsync();
        var response=await s.Admin.GetAsync(path); Assert.True(response.Headers.CacheControl?.NoStore);
        var html=WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()); Assert.Contains("Compromissos de SLA",html); Assert.Contains("50,0%",html);
        var result=await scope.ServiceProvider.GetRequiredService<IFiscalMetricsQuery>().ReadAsync(s.AdminId,MetricsMonth,1,default);
        Assert.Equal(50m,result.Sla.CompliancePercent); Assert.Empty(db.ChangeTracker.Entries());
        Assert.Equal(before,await db.Set<FiscalRoutineSla>().AsNoTracking().OrderBy(x=>x.Id).Select(x=>new{x.Id,x.Version,x.DueAt,x.ReleasedAt,x.IsCancelled}).ToArrayAsync());
        Assert.Equal(audit,await db.AuditEvents.CountAsync());
    }

    [Fact]
    public async Task Fiscal_sla_metrics_terminal_results_remain_fixed_when_clock_moves_and_cancelled_only_has_no_rate()
    {
        await using var s=await MetricsScenario(); await SlaMetric(s,1,FiscalSlaStatus.Cancelled);
        var state=await Metrics(s); Assert.Equal(1,state.Sla.Cancelled); Assert.Null(state.Sla.CompliancePercent);
        await SlaMetric(s,2,FiscalSlaStatus.Met); await SlaMetric(s,3,FiscalSlaStatus.Breached);
        var now=s.Factory.Clock.UtcNow;
        s.Factory.Clock.FixedNow=now.AddYears(1); var future=await Metrics(s);
        s.Factory.Clock.FixedNow=now.AddYears(-1); var past=await Metrics(s);
        Assert.Equal(future.Sla,past.Sla); Assert.Equal(50m,future.Sla.CompliancePercent); Assert.Equal(2,future.Sla.WithResult);
    }
}
