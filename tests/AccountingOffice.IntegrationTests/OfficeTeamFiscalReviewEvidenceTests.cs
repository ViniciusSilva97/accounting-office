using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Reviewer_release_and_evidence_writes_share_the_frozen_workflow_and_transaction_lock()
    {
        await using var s = await OfficeScenario.CreateAsync();
        var period = new DateOnly(2042, 2, 1);
        Guid routineId;
        Guid versionId;
        Guid secondVersionId;
        var initialId = Guid.NewGuid();
        var concurrentId = Guid.NewGuid();
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var routines = scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>();
            await routines.StartAsync(s.AdminId, s.ClientId, period, default);
            await routines.PlanAsync(s.AdminId, s.ClientId, period, s.MemberId, period.AddDays(10), default);
            await routines.AssignReviewerAsync(s.AdminId, s.ClientId, period, s.AdminId, default);
            var routine = (await routines.GetAsync(s.AdminId, s.ClientId, period, default)).Routine!;
            routineId = routine.Id;
            var client = await db.Clients.SingleAsync(row => row.Id == s.ClientId);
            var actor = await db.TeamMembers.SingleAsync(row => row.Id == s.AdminId);
            var document = ClientDocument.Create(client.OfficeId, client.Id, ClientDocumentActorKind.OfficeMember,
                s.AdminId, "Conferência conjunta fictícia", ClientDocumentCategory.Fiscal, period,
                EvidenceFile(), DateTimeOffset.UtcNow);
            db.ClientDocuments.Add(document);
            await db.SaveChangesAsync();
            versionId = document.Versions.Single().Id;
            await scope.ServiceProvider.GetRequiredService<IFiscalRoutineEvidenceService>()
                .RecordAsync(s.MemberId, s.ClientId, period, initialId, versionId, default);
            document.AddOfficeVersion(actor, EvidenceFile(), DateTimeOffset.UtcNow);
            var documents = scope.ServiceProvider.GetRequiredService<IClientDocumentRepository>();
            var version = document.Versions.OrderByDescending(row => row.Number).First();
            documents.AddVersion(version);
            documents.AddActivity(document.Activities.Last());
            await db.SaveChangesAsync();
            secondVersionId = version.Id;
            await routines.CompleteAsync(s.MemberId, s.ClientId, period, routine.Steps[0], default);
            await routines.CompleteAsync(s.MemberId, s.ClientId, period, routine.Steps[1], default);
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => routines.CompleteAsync(
                s.MemberId, s.ClientId, period, FiscalRoutineStep.ReleaseForExternalProcessing, default));
        }

        async Task Release()
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>().CompleteAsync(
                s.AdminId, s.ClientId, period, FiscalRoutineStep.ReleaseForExternalProcessing, default);
        }
        async Task<bool> Record()
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            try
            {
                await scope.ServiceProvider.GetRequiredService<IFiscalRoutineEvidenceService>().RecordAsync(
                    s.MemberId, s.ClientId, period, concurrentId, secondVersionId, default);
                return true;
            }
            catch (DomainValidationException) { return false; }
        }

        var record = Record();
        await Task.WhenAll(record, Release());
        await using var check = s.Factory.Services.CreateAsyncScope();
        var services = check.ServiceProvider;
        var checkDb = services.GetRequiredService<AccountingOfficeDbContext>();
        var restored = await checkDb.Set<FiscalRoutine>().AsNoTracking().SingleAsync(row => row.Id == routineId);
        Assert.True(restored.IsComplete);
        Assert.Equal(1, restored.WorkflowVersion);
        Assert.Equal(3, restored.TotalSteps);
        Assert.Equal(s.AdminId, restored.ReviewerId);
        Assert.Equal(s.MemberId, restored.AssigneeId);
        Assert.Equal(new[] { FiscalRoutineStep.ReviewDocuments, FiscalRoutineStep.ResolvePendingItems,
            FiscalRoutineStep.ReleaseForExternalProcessing }, restored.Steps);
        var entries = await checkDb.Set<FiscalRoutineEvidence>().AsNoTracking()
            .Where(row => row.RoutineId == routineId).ToArrayAsync();
        Assert.Equal(versionId, Assert.Single(entries, row => row.Id == initialId).VersionId);
        Assert.Equal(await record, entries.Any(row => row.Id == concurrentId && row.VersionId == secondVersionId));
        var evidence = services.GetRequiredService<IFiscalRoutineEvidenceService>();
        await Assert.ThrowsAsync<DomainValidationException>(() => evidence.WithdrawAsync(
            s.AdminId, s.ClientId, period, initialId, default));
        await Assert.ThrowsAsync<DomainValidationException>(() => evidence.RecordAsync(
            s.AdminId, s.ClientId, period, Guid.NewGuid(), Guid.NewGuid(), default));
    }
}
