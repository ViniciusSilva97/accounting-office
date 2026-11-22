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
    [Fact]
    public async Task Monthly_automation_identifies_a_different_operational_authorizer_from_preparation_and_responsibility()
    {
        await using var s = await TemplateScenario();
        await ConfigureRecurrenceAsync(s, new(2072, 1, 1), s.MemberId);
        await ApproveAutomationAsync(s, await ReadApprovalAsync(s));
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var rule = await db.Set<FiscalRecurrence>().SingleAsync();
        var other = new TeamMember(rule.OfficeId, "operational@example.com", "Autorizador operacional", TeamRole.Admin, s.Factory.Clock.UtcNow);
        db.Add(other); await db.SaveChangesAsync();
        var service = scope.ServiceProvider.GetRequiredService<IFiscalAutomationService>();
        var state = await service.ReadAsync(other.Id, s.ClientId, 1, default);
        await service.ActivateAsync(other.Id, s.ClientId, AutomationDraft(state), state.Preparation.History[0].Id,
            state.Preparation.Configuration.Model.Selection, state.Preparation.Configuration.TimeZone.Id, true, default);
        state = await ReadAutomation(s);
        Assert.Equal(other.Id, state.Authorization!.AuthorizedById);
        Assert.Equal("Autorizador operacional", state.Preparation.Names[other.Id]);
        Assert.Equal(s.AdminId, state.Preparation.History[0].ActorId);
        Assert.Equal(s.MemberId, state.Authorization.ResponsibleId);
    }

    [Fact]
    public async Task Monthly_automation_migration_scope_and_immutable_records_preserve_existing_data()
    {
        await using var s = await TemplateScenario(completedFiscal: true);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync("AddFiscalAutomationApprovals");
            Assert.True((await db.Set<FiscalRoutine>().SingleAsync(x => x.ClientId == s.ClientId && x.Period == new DateOnly(2026, 11, 1))).IsComplete);
            await migrator.MigrateAsync();
        }
        var state = await AuthorizeAutomation(s, new(2067, 1, 1));
        await Processor(s).ProcessAsync(state.Policy!.Id, default);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var foreign = await db.TeamMembers.SingleAsync(x => x.Email == "foreign@example.com");
            var wrong = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"""UPDATE fiscal_automation_authorizations SET "AuthorizedById" = {foreign.Id} WHERE "Id" = {state.Authorization!.Id}"""));
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, wrong.SqlState);
            var run = await db.Set<FiscalAutomationRun>().AsNoTracking().SingleAsync();
            wrong = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"""UPDATE fiscal_automation_runs SET "AttemptId" = {Guid.NewGuid()} WHERE "Id" = {run.Id}"""));
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, wrong.SqlState);
            var invalid = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"""UPDATE fiscal_automation_authorizations SET "Day" = 31 WHERE "Id" = {state.Authorization!.Id}"""));
            Assert.Equal(PostgresErrorCodes.CheckViolation, invalid.SqlState);
            var migrator = db.GetService<IMigrator>();
            var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
            var refusal = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync("AddFiscalAutomationApprovals"));
            Assert.Contains("Preserve as autorizações", refusal.MessageText);
            await migrator.MigrateAsync();
            Assert.Equal(applied, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
        }
        foreach (var type in new[] { "authorization", "attempt", "run", "policy" })
        foreach (var sync in new[] { false, true })
        foreach (var delete in new[] { false, true })
        {
            if (type == "policy" && !delete) continue;
            await using var scope = s.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            object entity = type switch { "authorization" => await db.Set<FiscalAutomationAuthorization>().SingleAsync(),
                "attempt" => await db.Set<FiscalAutomationAttempt>().SingleAsync(), "run" => await db.Set<FiscalAutomationRun>().SingleAsync(),
                _ => await db.Set<FiscalAutomationPolicy>().SingleAsync() };
            if (delete) db.Remove(entity);
            else if (type == "authorization") db.Entry(entity).Property("Reason").CurrentValue = "Reescrita";
            else if (type == "attempt") db.Entry(entity).Property("Number").CurrentValue = 3;
            else db.Entry(entity).Property("Executor").CurrentValue = "Membro";
            if (sync) Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
            else await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
    }
    [Theory]
    [InlineData(false, FiscalAutomationFailure.ActorUnavailable)]
    [InlineData(true, FiscalAutomationFailure.OfficeUnavailable)]
    public async Task Monthly_automation_revalidates_authorizer_and_office_without_human_impersonation(bool office, FiscalAutomationFailure failure)
    {
        await using var s = await TemplateScenario();
        var state = await AuthorizeAutomation(s, new(2068, 1, 1));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            if (office) { var row = await db.Offices.SingleAsync(x => x.Id == state.Policy!.OfficeId); db.Entry(row).Property(x => x.IsActive).CurrentValue = false; }
            else { var row = await db.TeamMembers.SingleAsync(x => x.Id == s.AdminId); db.Entry(row).Property(x => x.Role).CurrentValue = TeamRole.Accountant; }
            await db.SaveChangesAsync();
        }
        await Processor(s).ProcessAsync(state.Policy!.Id, default);
        await using var verify = s.Factory.Services.CreateAsyncScope();
        var database = verify.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        Assert.Equal(failure, (await database.Set<FiscalAutomationRun>().SingleAsync()).Failure);
        Assert.Equal(FiscalAutomationStatus.NeedsReview, (await database.Set<FiscalAutomationPolicy>().SingleAsync()).Status);
        Assert.False(await database.Set<FiscalRoutine>().AnyAsync(x => x.Period == new DateOnly(2068, 1, 1)));
    }
    [Fact]
    public async Task Monthly_automation_stale_operational_forms_scope_and_schedule_are_rejected()
    {
        await using var s = await TemplateScenario();
        var state = await AuthorizeAutomation(s, new(2069, 1, 1));
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IFiscalAutomationService>();
        var draft = AutomationDraft(state);
        await Assert.ThrowsAsync<DomainValidationException>(() => service.PreviewAsync(s.AdminId, s.ClientId, draft with { Day = 31 }, default));
        await Assert.ThrowsAsync<DomainValidationException>(() => service.PreviewAsync(s.AdminId, s.ClientId, draft with { Reason = "" }, default));
        await Assert.ThrowsAsync<DomainConflictException>(() => service.ActivateAsync(s.AdminId, s.ClientId, draft, Guid.NewGuid(),
            state.Preparation.Configuration.Model.Selection, state.Preparation.Configuration.TimeZone.Id, true, default));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => service.ReadAsync(s.MemberId, s.ClientId, 1, default));
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var foreignClient = await db.Clients.Where(x => x.LegalName == "Cliente externo da fixture").Select(x => x.Id).SingleAsync();
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => service.ReadAsync(s.AdminId, foreignClient, 1, default));
        await Assert.ThrowsAsync<DomainValidationException>(() => ReadAutomation(s, 0));
        await service.PauseAsync(s.AdminId, s.ClientId, state.Policy!.Version, default);
        await Assert.ThrowsAsync<DomainConflictException>(() => service.ActivateAsync(s.AdminId, s.ClientId, draft,
            state.Preparation.History[0].Id, state.Preparation.Configuration.Model.Selection, state.Preparation.Configuration.TimeZone.Id, true, default));
        Assert.False(await Processor(s).ProcessAsync(state.Policy.Id, default));
        Assert.Single(await db.Set<FiscalAutomationAuthorization>().AsNoTracking().ToArrayAsync());
    }
    [Fact]
    public async Task Monthly_automation_future_catalog_revision_requires_review_and_history_is_bounded()
    {
        await using var s = await TemplateScenario();
        var family = Guid.NewGuid();
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var catalog = scope.ServiceProvider.GetRequiredService<IFiscalTemplateCatalog>();
            await catalog.PublishAsync(s.AdminId, SelectionDraft(family, 0, new(2070, 1, 1), "Inicial"), default);
            await catalog.PublishAsync(s.AdminId, SelectionDraft(family, 1, new(2071, 10, 1), "Futura"), default);
        }
        var state = await AuthorizeAutomation(s, new(2070, 1, 1), family: family);
        var processor = Processor(s);
        for (var month = new DateOnly(2070, 1, 1); month <= new DateOnly(2071, 10, 1); month = month.AddMonths(1))
        {
            s.Factory.Clock.FixedNow = new DateTimeOffset(month.Year, month.Month, 1, 12, 0, 0, TimeSpan.Zero);
            Assert.True(await processor.ProcessAsync(state.Policy!.Id, default));
        }
        state = await ReadAutomation(s);
        Assert.Equal(FiscalAutomationStatus.NeedsReview, state.Policy!.Status);
        Assert.Equal(FiscalAutomationFailure.SourceChanged, state.Runs[0].Failure);
        Assert.Equal(20, state.Runs.Count); Assert.True(state.HasNext);
        Assert.Equal(2, (await ReadAutomation(s, 2)).Runs.Count);
        Assert.Equal(new DateOnly(2071, 10, 1), state.Preparation.Configuration.Recurrence!.NextPeriod);
    }
}
