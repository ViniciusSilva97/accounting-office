using System.Net;
using AccountingOffice.Application.Offices;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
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
    private static readonly DateOnly SlaMonth = new(2075,1,1);
    private static async Task<FiscalSlaDetail> ReadSla(OfficeScenario s, Guid? actor = null)
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IFiscalRoutineSlaService>().ReadSlaAsync(actor ?? s.AdminId, s.ClientId, SlaMonth, default);
    }
    private static async Task PlanSla(OfficeScenario s, int version, string deadline = "2075-01-10T14:00", string reason = "Compromisso conferido", Guid? actor = null)
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IFiscalRoutineSlaService>().PlanSlaAsync(actor ?? s.AdminId, s.ClientId,
            SlaMonth, version, deadline, "America/Sao_Paulo", reason, default);
    }
    private static async Task CancelSla(OfficeScenario s, int version, string reason = "Dispensa conferida")
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IFiscalRoutineSlaService>().CancelSlaAsync(s.AdminId, s.ClientId, SlaMonth, version, reason, default);
    }
    private static async Task ReleaseSlaRoutine(OfficeScenario s)
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>().CompleteAsync(s.AdminId, s.ClientId, SlaMonth, FiscalRoutineStep.ReleaseForExternalProcessing, default);
    }

    [Fact]
    public async Task Fiscal_sla_http_justified_lifecycle_antiforgery_and_history_are_available_from_routine()
    {
        await using var s = await TemplateScenario(); await DependencyRoutine(s, SlaMonth);
        var path = $"/clients/{s.ClientId}/fiscal-sla?competencia=2075-01";
        Assert.Contains("SLA de liberação", WebUtility.HtmlDecode(await s.Admin.GetStringAsync($"/clients/{s.ClientId}/fiscal-routine?competencia=2075-01")));
        using var anonymous = Browser(s.Factory); Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync(path)).StatusCode);
        var response = await s.Admin.GetAsync(path); Assert.True(response.Headers.CacheControl?.NoStore);
        var token = ExtractAntiforgeryToken(await response.Content.ReadAsStringAsync());
        Dictionary<string,string> Fields(int version, string reason, string? csrf = null) => new()
        { ["version"] = version.ToString(), ["deadline"] = "2075-01-10T14:00", ["timezoneId"] = "America/Sao_Paulo",
            ["reason"] = reason, ["__RequestVerificationToken"] = csrf ?? token };
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Admin.PostAsync(path+"&handler=Plan", new FormUrlEncodedContent(Fields(0,"Motivo","invalid")))).StatusCode);
        var reason = "<script>ficticio</script>";
        Assert.Equal(HttpStatusCode.Redirect, (await s.Admin.PostAsync(path+"&handler=Plan", new FormUrlEncodedContent(Fields(0,reason)))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await s.Admin.PostAsync(path+"&handler=Plan", new FormUrlEncodedContent(Fields(0,reason)))).StatusCode);
        Assert.DoesNotContain(reason, await s.Admin.GetStringAsync(path));
        var state = await ReadSla(s); Assert.Single(state.History); Assert.Equal(1, state.Sla!.Version);
        Assert.Equal(HttpStatusCode.Redirect, (await s.Admin.PostAsync(path+"&handler=Cancel", new FormUrlEncodedContent(Fields(1,"Dispensa")))).StatusCode);
        state = await ReadSla(s); Assert.Equal(FiscalSlaStatus.Cancelled, state.Status);
        Assert.Equal(HttpStatusCode.Redirect, (await s.Admin.PostAsync(path+"&handler=Plan", new FormUrlEncodedContent(Fields(2,"Reativação")))).StatusCode);
        state = await ReadSla(s); Assert.Equal(3, state.Sla!.Version); Assert.Equal(3, state.History.Count);
        Assert.True(state.History[0].Change.Before!.IsCancelled);
        await Assert.ThrowsAsync<DomainConflictException>(() => PlanSla(s, 1, "2075-01-11T14:00"));
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Admin.GetAsync(path.Replace("2075-01","invalid"))).StatusCode);
    }

    [Theory]
    [InlineData(0, FiscalSlaStatus.Met)]
    [InlineData(1, FiscalSlaStatus.Breached)]
    public async Task Fiscal_sla_release_records_inclusive_utc_result_and_freezes_it(int secondsLate, FiscalSlaStatus expected)
    {
        await using var s = await TemplateScenario(); await DependencyRoutine(s, SlaMonth, 2);
        await PlanSla(s, 0); var before = await ReadSla(s); var due = before.Sla!.DueAt;
        Assert.Equal(new DateTimeOffset(2075,1,10,17,0,0,TimeSpan.Zero), due);
        s.Factory.Clock.FixedNow = due.AddSeconds(secondsLate); await ReleaseSlaRoutine(s); await ReleaseSlaRoutine(s);
        var state = await ReadSla(s); Assert.Equal(expected, state.Status); Assert.False(state.CanWrite);
        Assert.Equal(due.AddSeconds(secondsLate), state.Sla!.ReleasedAt); Assert.Equal(s.AdminId, state.Sla.ReleasedById);
        Assert.Equal(2,state.Sla.Version); Assert.Equal(2,state.History.Count);
        s.Factory.Clock.FixedNow = due.AddYears(secondsLate == 0 ? 1 : -1);
        Assert.Equal(expected, (await ReadSla(s)).Status);
        await Assert.ThrowsAsync<DomainConflictException>(() => PlanSla(s,2,"2075-01-12T14:00"));
        await Assert.ThrowsAsync<DomainConflictException>(() => CancelSla(s,2));
    }

    [Fact]
    public async Task Fiscal_sla_release_and_audit_roll_back_together_after_induced_failure()
    {
        await using var s = await TemplateScenario(); await DependencyRoutine(s,SlaMonth,2); await PlanSla(s,0);
        await using(var scope=s.Factory.Services.CreateAsyncScope())
        {
            var db=scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            await db.Database.ExecuteSqlRawAsync("""
                CREATE FUNCTION sla_audit_probe() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN IF NEW."ObjectType" = 'FiscalRoutineSla' THEN RAISE EXCEPTION 'fictitious audit failure'; END IF; RETURN NEW; END $$;
                CREATE TRIGGER sla_audit_probe BEFORE INSERT ON audit_events FOR EACH ROW EXECUTE FUNCTION sla_audit_probe();
                """);
        }
        await Assert.ThrowsAsync<DbUpdateException>(()=>ReleaseSlaRoutine(s));
        await using(var scope=s.Factory.Services.CreateAsyncScope())
        {
            var db=scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var routine=await db.Set<FiscalRoutine>().SingleAsync(x=>x.ClientId==s.ClientId && x.Period==SlaMonth);
            Assert.Equal(2,routine.CompletedSteps); var sla=await db.Set<FiscalRoutineSla>().SingleAsync();
            Assert.Null(sla.ReleasedAt); Assert.Equal(1,sla.Version);
            Assert.Single(await db.AuditEvents.Where(x=>x.ObjectType==nameof(FiscalRoutineSla)).ToArrayAsync());
            await db.Database.ExecuteSqlRawAsync("DROP TRIGGER sla_audit_probe ON audit_events; DROP FUNCTION sla_audit_probe();");
        }
        await ReleaseSlaRoutine(s); Assert.Equal(2,(await ReadSla(s)).Sla!.Version);
    }

    [Fact]
    public async Task Fiscal_sla_concurrent_edits_and_release_never_overwrite_a_frozen_result()
    {
        await using var s=await TemplateScenario(); await DependencyRoutine(s,SlaMonth,2);
        await Task.WhenAll(PlanSla(s,0),PlanSla(s,0)); Assert.Single((await ReadSla(s)).History);
        async Task<bool> Edit(string deadline)
        {
            try { await PlanSla(s,1,deadline); return true; } catch(DomainConflictException) { return false; }
        }
        var results=await Task.WhenAll(Edit("2075-01-11T14:00"),Edit("2075-01-12T14:00")); Assert.Single(results,x=>x);
        async Task<bool> FinalEdit()
        {
            try { await PlanSla(s,2,"2075-01-13T14:00"); return true; } catch(DomainConflictException) { return false; }
        }
        var edit=FinalEdit(); var release=ReleaseSlaRoutine(s); var edited=await edit; await release;
        var state=await ReadSla(s); Assert.Equal(edited?4:3,state.Sla!.Version);
        Assert.NotNull(state.Sla.ReleasedAt); Assert.False(state.CanWrite);
        Assert.Equal(state.Sla.Version,state.History.Count);
    }

    [Fact]
    public async Task Fiscal_sla_current_scope_timezone_and_viewer_rules_preserve_unconfigured_old_routines()
    {
        await using var s=await TemplateScenario(completedFiscal:true); await DependencyRoutine(s,SlaMonth);
        await using var scope=s.Factory.Services.CreateAsyncScope(); var db=scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var service=scope.ServiceProvider.GetRequiredService<IFiscalRoutineSlaService>();
        var old=await service.ReadSlaAsync(s.AdminId,s.ClientId,new(2026,11,1),default); Assert.Null(old.Sla); Assert.False(old.CanWrite);
        await Assert.ThrowsAsync<DomainConflictException>(()=>service.PlanSlaAsync(s.AdminId,s.ClientId,new(2026,11,1),0,"2075-01-10T14:00","America/Sao_Paulo","Motivo",default));
        await Assert.ThrowsAsync<DomainAuthorizationException>(()=>ReadSla(s,s.ContactId));
        var foreign=await db.TeamMembers.SingleAsync(x=>x.Email=="foreign@example.com");
        db.Entry(foreign).Property(x=>x.IsActive).CurrentValue=true; await db.SaveChangesAsync();
        await Assert.ThrowsAsync<DomainAuthorizationException>(()=>ReadSla(s,foreign.Id));
        var otherClient=await db.Clients.Where(x=>x.OfficeId==foreign.OfficeId).Select(x=>x.Id).SingleAsync();
        await Assert.ThrowsAsync<DomainAuthorizationException>(()=>service.ReadSlaAsync(s.AdminId,otherClient,SlaMonth,default));
        var member=await db.TeamMembers.SingleAsync(x=>x.Id==s.MemberId); db.Entry(member).Property(x=>x.Role).CurrentValue=TeamRole.Viewer; await db.SaveChangesAsync();
        Assert.Null((await ReadSla(s,s.MemberId)).Sla);
        await Assert.ThrowsAsync<DomainAuthorizationException>(()=>PlanSla(s,0,actor:s.MemberId));
        var office=await db.Offices.SingleAsync(x=>x.Id==member.OfficeId); db.Entry(office).Property(x=>x.Timezone).CurrentValue="UTC"; await db.SaveChangesAsync();
        await Assert.ThrowsAsync<DomainConflictException>(()=>PlanSla(s,0)); Assert.Null((await ReadSla(s)).Sla);
    }

    [Fact]
    public async Task Fiscal_sla_history_uses_versions_when_clock_is_equal_or_moves_back_and_cancelled_sla_has_no_result()
    {
        await using var s=await TemplateScenario(); await DependencyRoutine(s,SlaMonth,2); await PlanSla(s,0);
        var now=s.Factory.Clock.UtcNow; s.Factory.Clock.FixedNow=now;
        for(var i=1;i<=22;i++)
        {
            if(i==22) s.Factory.Clock.FixedNow=now.AddDays(-1);
            await PlanSla(s,i,new DateTime(2075,1,10,14,0,0).AddDays(i).ToString("yyyy-MM-dd'T'HH:mm"));
        }
        var state=await ReadSla(s); Assert.Equal(20,state.History.Count); Assert.Equal(23,state.History[0].Change.After.Version);
        Assert.Equal(4,state.History[^1].Change.After.Version); Assert.NotNull(state.History[0].Change.Before);
        await CancelSla(s,23); await CancelSla(s,23); await CancelSla(s,24);
        await ReleaseSlaRoutine(s); state=await ReadSla(s);
        Assert.Equal(FiscalSlaStatus.Cancelled,state.Status); Assert.Null(state.Sla!.ReleasedAt); Assert.False(state.CanWrite);
    }

    [Fact]
    public void Fiscal_sla_local_time_rejects_dst_gaps_ambiguity_and_invalid_formats()
    {
        var zone=OfficeTimeZoneResolver.Resolve("America/New_York");
        Assert.Throws<DomainValidationException>(()=>OfficeLocalTime.ParseMinute("2026-03-08T02:30",zone));
        Assert.Throws<DomainValidationException>(()=>OfficeLocalTime.ParseMinute("2026-11-01T01:30",zone));
        Assert.Throws<DomainValidationException>(()=>OfficeLocalTime.ParseMinute("invalid",zone));
        Assert.Throws<DomainValidationException>(()=>OfficeLocalTime.ParseMinute("2026-01-01T10:00Z",zone));
        Assert.Equal(new DateTimeOffset(2026,1,1,15,0,0,TimeSpan.Zero),OfficeLocalTime.ParseMinute("2026-01-01T10:00",zone));
    }

    [Fact]
    public async Task Fiscal_sla_migration_fks_and_both_save_protections_preserve_result_and_history()
    {
        await using var s=await TemplateScenario(completedFiscal:true); await DependencyRoutine(s,SlaMonth,2);
        await using(var scope=s.Factory.Services.CreateAsyncScope())
        {
            var db=scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>(); var migrator=db.GetService<IMigrator>();
            await migrator.MigrateAsync("AddFiscalRoutineDependencies"); await migrator.MigrateAsync(); Assert.Empty(await db.Set<FiscalRoutineSla>().ToArrayAsync());
        }
        await PlanSla(s,0); await ReleaseSlaRoutine(s);
        foreach(var field in new[]{"delete","DueAt","ReleasedAt","Reason","CreatedAt","audit"})
        foreach(var sync in new[]{false,true})
        {
            await using var scope=s.Factory.Services.CreateAsyncScope(); var db=scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var sla=await db.Set<FiscalRoutineSla>().SingleAsync();
            if(field=="delete") db.Remove(sla);
            else if(field=="audit") db.Entry(await db.AuditEvents.FirstAsync(x=>x.ObjectType==nameof(FiscalRoutineSla))).Property(x=>x.MetadataJson).CurrentValue="{}";
            else if(field=="Reason") db.Entry(sla).Property(x=>x.Reason).CurrentValue="Reescrito";
            else db.Entry(sla).Property(field).CurrentValue=DateTimeOffset.UtcNow;
            if(sync) Assert.Throws<InvalidOperationException>(()=>db.SaveChanges()); else await Assert.ThrowsAsync<InvalidOperationException>(()=>db.SaveChangesAsync());
        }
        await using var verify=s.Factory.Services.CreateAsyncScope(); var check=verify.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var bad=await Assert.ThrowsAsync<PostgresException>(()=>check.Database.ExecuteSqlRawAsync("""UPDATE fiscal_routine_slas SET "ReleasedById" = NULL"""));
        Assert.Equal(PostgresErrorCodes.CheckViolation,bad.SqlState);
        var foreign=await check.TeamMembers.SingleAsync(x=>x.Email=="foreign@example.com");
        bad=await Assert.ThrowsAsync<PostgresException>(()=>check.Database.ExecuteSqlInterpolatedAsync($"""UPDATE fiscal_routine_slas SET "UpdatedById" = {foreign.Id}"""));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation,bad.SqlState);
        bad=await Assert.ThrowsAsync<PostgresException>(()=>check.GetService<IMigrator>().MigrateAsync("AddFiscalRoutineDependencies"));
        Assert.Contains("Preserve o SLA fiscal",bad.MessageText); await check.GetService<IMigrator>().MigrateAsync();
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Fiscal_sla_waiting_write_revalidates_authorization_even_with_old_tracked_actor(bool cancel)
    {
        await using var s=await TemplateScenario(); await DependencyRoutine(s,SlaMonth); await PlanSla(s,0);
        await using var operation=s.Factory.Services.CreateAsyncScope(); var db=operation.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        await db.TeamMembers.SingleAsync(x=>x.Id==s.MemberId);
        await db.Clients.Include(x=>x.Assignments).SingleAsync(x=>x.Id==s.ClientId);
        await using var gate=new NpgsqlConnection(db.Database.GetConnectionString()); await gate.OpenAsync();
        await using var tx=await gate.BeginTransactionAsync();
        var key=FormattableString.Invariant($"fiscal-routine:{s.ClientId:D}:{SlaMonth.DayNumber}");
        await using(var command=new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@key,0))",gate,tx))
        { command.Parameters.AddWithValue("key",key); await command.ExecuteNonQueryAsync(); }
        var service=operation.ServiceProvider.GetRequiredService<IFiscalRoutineSlaService>();
        var pending=cancel ? service.CancelSlaAsync(s.MemberId,s.ClientId,SlaMonth,1,"Dispensa",default)
            : service.PlanSlaAsync(s.MemberId,s.ClientId,SlaMonth,1,"2075-01-11T14:00","America/Sao_Paulo","Alteração",default);
        try
        {
            var waiting=false; var limit=DateTimeOffset.UtcNow.AddSeconds(10);
            while(!waiting && DateTimeOffset.UtcNow<limit)
            {
                await using var scope=s.Factory.Services.CreateAsyncScope();
                waiting=await scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>().Database.SqlQuery<bool>($"""
                    SELECT EXISTS(SELECT 1 FROM pg_stat_activity WHERE {gate.ProcessID} = ANY(pg_blocking_pids(pid))) AS "Value"
                    """).SingleAsync();
                if(!waiting) await Task.Delay(20);
            }
            Assert.True(waiting);
            await using var update=s.Factory.Services.CreateAsyncScope(); var write=update.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var member=await write.TeamMembers.SingleAsync(x=>x.Id==s.MemberId); write.Entry(member).Property(x=>x.Role).CurrentValue=TeamRole.Viewer;
            await write.SaveChangesAsync();
        }
        finally { await tx.RollbackAsync(); }
        await Assert.ThrowsAsync<DomainAuthorizationException>(()=>pending);
        var state=await ReadSla(s); Assert.Equal(1,state.Sla!.Version); Assert.False(state.Sla.IsCancelled); Assert.Single(state.History);
    }

}
