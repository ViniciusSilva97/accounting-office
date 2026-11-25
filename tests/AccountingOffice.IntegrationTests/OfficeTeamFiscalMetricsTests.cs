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
    private static readonly DateOnly MetricsMonth = new(2076,3,1);
    private static Task<OfficeScenario> MetricsScenario() => OfficeScenario.CreateAsync(withOtherClient: false,
        databaseConnection: Environment.GetEnvironmentVariable("TEST_DATABASE_CONNECTION") ?? DefaultConnection);
    private static async Task<Guid> MetricClient(OfficeScenario s, int number, DateOnly? period = null,
        int steps = 0, Guid? assignee = null, DateOnly? due = null, ClientStatus status = ClientStatus.Onboarding)
    {
        await using var scope=s.Factory.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var admin=await db.TeamMembers.SingleAsync(x=>x.Id==s.AdminId);
        var client=Client.Register(admin,admin,new(EntityType.Company,$"88{number:D10}66","Empresa fictícia "+number,null,
            ServiceScope.Mixed,null,null,new(2026,11,1)),new(2026,11,1),DateTimeOffset.UtcNow);
        db.Add(client); db.Entry(client).Property(x=>x.Status).CurrentValue=status;
        if(period is { } month)
        {
            var routine=new FiscalRoutine(admin.OfficeId,client.Id,month); routine.Plan(assignee,due);
            for(var i=0;i<steps;i++) routine.Complete((FiscalRoutineStep)i,false,s.AdminId);
            db.Add(routine);
        }
        await db.SaveChangesAsync(); return client.Id;
    }
    private static async Task<FiscalMetricsSnapshot> Metrics(OfficeScenario s, Guid? actor=null, int page=1)
    {
        await using var scope=s.Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IFiscalMetricsQuery>().ReadAsync(actor??s.AdminId,MetricsMonth,page,default);
    }

    [Fact]
    public async Task Fiscal_metrics_count_current_state_without_treating_closed_clients_or_past_completed_deadlines_as_overdue()
    {
        await using var s=await MetricsScenario(); s.Factory.Clock.FixedNow=new DateTimeOffset(2076,3,20,15,0,0,TimeSpan.Zero);
        var today=new DateOnly(2076,3,20);
        await MetricClient(s,1,MetricsMonth,2,s.AdminId,today.AddDays(-1));
        await MetricClient(s,2,MetricsMonth,3,s.MemberId,today.AddDays(-5));
        await MetricClient(s,3,MetricsMonth,0,s.MemberId,today);
        await MetricClient(s,4,MetricsMonth);
        await MetricClient(s,5,status:ClientStatus.Suspended);
        await MetricClient(s,6,MetricsMonth,due:today.AddDays(1),status:ClientStatus.Closed);
        await MetricClient(s,7,status:ClientStatus.Closed);
        await MetricClient(s,8,status:ClientStatus.Active);
        await MetricClient(s,9,MetricsMonth.AddMonths(1));
        var result=await Metrics(s); var t=result.Totals;
        Assert.Equal(new FiscalMetricsTotals(8,3,5,1,4,1,1,1,2),t); Assert.Equal(20m,t.CompletionPercent);
        Assert.Equal(t.Clients,t.NotStarted+t.Started); Assert.Equal(t.Started,t.Completed+t.Open);
        Assert.Equal(3,result.Rows.Count); Assert.Equal("Sem responsável",result.Rows[0].Name);
        Assert.Equal(2,result.Rows[0].Open); Assert.Equal(today,result.Today);
    }

    [Fact]
    public async Task Fiscal_metrics_http_no_store_filters_and_escaped_responsibility_names_are_read_only()
    {
        await using var s=await MetricsScenario(); await MetricClient(s,1,MetricsMonth,assignee:s.AdminId);
        const string malicious="<script>ficticio</script>";
        await using(var scope=s.Factory.Services.CreateAsyncScope())
        {
            var db=scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var admin=await db.TeamMembers.SingleAsync(x=>x.Id==s.AdminId); db.Entry(admin).Property(x=>x.FullName).CurrentValue=malicious; await db.SaveChangesAsync();
        }
        const string path="/clients/fiscal-routines/metrics?competencia=2076-03";
        using var anonymous=Browser(s.Factory); Assert.Equal(HttpStatusCode.Redirect,(await anonymous.GetAsync(path)).StatusCode);
        var response=await s.Admin.GetAsync(path); Assert.Equal(HttpStatusCode.OK,response.StatusCode); Assert.True(response.Headers.CacheControl?.NoStore);
        var html=await response.Content.ReadAsStringAsync(); Assert.DoesNotContain(malicious,html); Assert.Contains(malicious,WebUtility.HtmlDecode(html));
        Assert.Contains("Indicadores da carteira",WebUtility.HtmlDecode(await s.Admin.GetStringAsync("/clients/fiscal-routines")));
        Assert.Equal(HttpStatusCode.BadRequest,(await s.Admin.GetAsync(path.Replace("2076-03","invalid"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await s.Admin.GetAsync(path+"&pagina=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await s.Admin.GetAsync(path+"&pagina=abc")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await s.Admin.GetAsync(path+"&pagina=10001")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await s.Colleague.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task Fiscal_metrics_revalidate_viewer_assignment_inactive_identity_and_office_even_with_tracked_entities()
    {
        await using var s=await MetricsScenario(); await DependencyRoutine(s,MetricsMonth);
        await MetricClient(s,1,MetricsMonth);
        await using var read=s.Factory.Services.CreateAsyncScope(); var db=read.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        await db.TeamMembers.SingleAsync(x=>x.Id==s.MemberId); await db.Clients.Include(x=>x.Assignments).SingleAsync(x=>x.Id==s.ClientId);
        var query=read.ServiceProvider.GetRequiredService<IFiscalMetricsQuery>();
        Assert.Equal(1,(await query.ReadAsync(s.MemberId,MetricsMonth,1,default)).Totals.Clients);
        await using(var update=s.Factory.Services.CreateAsyncScope())
        {
            var write=update.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var member=await write.TeamMembers.SingleAsync(x=>x.Id==s.MemberId); write.Entry(member).Property(x=>x.Role).CurrentValue=TeamRole.Viewer;
            await write.SaveChangesAsync();
        }
        Assert.Equal(1,(await query.ReadAsync(s.MemberId,MetricsMonth,1,default)).Totals.Started);
        await using(var update=s.Factory.Services.CreateAsyncScope())
        {
            var write=update.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var assignment=await write.ClientAssignments.SingleAsync(x=>x.UserId==s.MemberId && x.ClientId==s.ClientId && x.RevokedAt==null);
            write.Entry(assignment).Property(x=>x.RevokedAt).CurrentValue=DateTimeOffset.UtcNow; await write.SaveChangesAsync();
        }
        Assert.Equal(0,(await query.ReadAsync(s.MemberId,MetricsMonth,1,default)).Totals.Clients);
        await Assert.ThrowsAsync<DomainAuthorizationException>(()=>query.ReadAsync(s.ContactId,MetricsMonth,1,default));
        var foreign=await db.TeamMembers.SingleAsync(x=>x.Email=="foreign@example.com");
        await Assert.ThrowsAsync<DomainAuthorizationException>(()=>Metrics(s,foreign.Id));
        db.Entry(foreign).Property(x=>x.IsActive).CurrentValue=true; await db.SaveChangesAsync();
        var own=await Metrics(s,foreign.Id); Assert.Equal(1,own.Totals.Clients); Assert.Equal(0,own.Totals.Started);
        await MetricClient(s,2,MetricsMonth,assignee:foreign.Id);
        var admin=await Metrics(s); Assert.DoesNotContain(admin.Rows,x=>x.Name==foreign.FullName);
        Assert.Contains(admin.Rows,x=>x.AssigneeId==foreign.Id && x.Name=="Responsável indisponível");
    }

    [Fact]
    public async Task Fiscal_metrics_default_month_today_and_overdue_follow_the_office_day_across_utc_midnight()
    {
        await using var s=await MetricsScenario(); await MetricClient(s,1,MetricsMonth,due:new(2076,3,31));
        s.Factory.Clock.FixedNow=new DateTimeOffset(2076,4,1,0,5,0,TimeSpan.Zero);
        await using var scope=s.Factory.Services.CreateAsyncScope(); var query=scope.ServiceProvider.GetRequiredService<IFiscalMetricsQuery>();
        var result=await query.ReadAsync(s.AdminId,null,1,default);
        Assert.Equal(MetricsMonth,result.Period); Assert.Equal(new DateOnly(2076,3,31),result.Today);
        Assert.Equal(1,result.Totals.DueToday); Assert.Equal(0,result.Totals.Overdue);
        s.Factory.Clock.FixedNow=new DateTimeOffset(2076,4,1,3,5,0,TimeSpan.Zero);
        result=await query.ReadAsync(s.AdminId,null,1,default); Assert.Equal(MetricsMonth.AddMonths(1),result.Period); Assert.Equal(0,result.Totals.Started);
        result=await query.ReadAsync(s.AdminId,MetricsMonth,1,default); Assert.Equal(1,result.Totals.Overdue); Assert.Equal(0,result.Totals.DueToday);
    }

    [Fact]
    public async Task Fiscal_metrics_paginate_aggregated_responsibilities_without_changing_global_totals()
    {
        await using var s=await MetricsScenario(); var members=new List<Guid>();
        await using(var scope=s.Factory.Services.CreateAsyncScope())
        {
            var db=scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var office=await db.TeamMembers.Where(x=>x.Id==s.AdminId).Select(x=>x.OfficeId).SingleAsync();
            for(var i=0;i<51;i++)
            {
                var member=new TeamMember(office,$"metrics-{i}@example.com",$"Responsável {i:D2}",TeamRole.Analyst,DateTimeOffset.UtcNow);
                db.Add(member); members.Add(member.Id);
            }
            await db.SaveChangesAsync();
        }
        for(var i=0;i<members.Count;i++) await MetricClient(s,i+1,MetricsMonth,assignee:members[i]);
        var first=await Metrics(s); var second=await Metrics(s,page:2);
        Assert.Equal(50,first.Rows.Count); Assert.True(first.HasNext); Assert.Single(second.Rows); Assert.False(second.HasNext);
        Assert.Equal(51,first.ResponsibilityCount); Assert.Equal(first.Totals,second.Totals);
        Assert.Equal(52,first.Totals.Clients); Assert.Equal(51,first.Totals.Open); Assert.Equal(1,first.Totals.NotStarted);
        Assert.Empty(first.Rows.Select(x=>x.AssigneeId).Intersect(second.Rows.Select(x=>x.AssigneeId)));
        Assert.Empty((await Metrics(s,page:3)).Rows);
    }

    [Fact]
    public async Task Fiscal_metrics_empty_denominator_and_query_do_not_mutate_progress_deadlines_audit_or_tracking()
    {
        await using var s=await MetricsScenario(); var empty=await Metrics(s); Assert.Null(empty.Totals.CompletionPercent); Assert.Empty(empty.Rows);
        await MetricClient(s,1,MetricsMonth,1,s.AdminId,new(2076,3,10));
        await using var scope=s.Factory.Services.CreateAsyncScope(); var db=scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var before=await db.Set<FiscalRoutine>().AsNoTracking().Select(x=>new{x.Id,x.CompletedSteps,x.DueDate,x.AssigneeId}).ToArrayAsync();
        var audit=await db.AuditEvents.CountAsync(); var query=scope.ServiceProvider.GetRequiredService<IFiscalMetricsQuery>();
        var state=await query.ReadAsync(s.AdminId,MetricsMonth,1,default); Assert.Equal(0m,state.Totals.CompletionPercent); Assert.Empty(db.ChangeTracker.Entries());
        Assert.Equal(before,await db.Set<FiscalRoutine>().AsNoTracking().Select(x=>new{x.Id,x.CompletedSteps,x.DueDate,x.AssigneeId}).ToArrayAsync());
        Assert.Equal(audit,await db.AuditEvents.CountAsync());
        await Assert.ThrowsAsync<DomainValidationException>(()=>query.ReadAsync(s.AdminId,new(2076,3,2),1,default));
        await Assert.ThrowsAsync<DomainValidationException>(()=>query.ReadAsync(s.AdminId,DateOnly.MinValue,1,default));
    }
}
