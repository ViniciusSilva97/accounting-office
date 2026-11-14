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
    public async Task Fiscal_reviewer_is_independent()
    {
        await using var s = await OfficeScenario.CreateAsync();
        await VerifyFiscalReviewer(s.Factory, s.Admin, s.Colleague, s.ClientId, s.AdminId, s.MemberId);
    }

    private static async Task VerifyFiscalReviewer(AccountingOfficeApiFactory factory, HttpClient admin,
        HttpClient colleague, Guid clientId, Guid adminId, Guid memberId)
    {
        const string period = "2040-02";
        var month = new DateOnly(2040, 2, 1);
        var path = $"/clients/{clientId}/fiscal-routine";
        var page = path + "?competencia=" + period;
        var adminToken = ExtractAntiforgeryToken(await admin.GetStringAsync(page));
        var colleagueToken = ExtractAntiforgeryToken(await colleague.GetStringAsync(page));
        using var anonymous = Browser(factory);
        Assert.Equal(HttpStatusCode.Redirect, (await PostFiscalReviewer(anonymous, path, "", period, adminId)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostFiscalReviewer(admin, path, adminToken, period, adminId)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await PostFiscalRoutine(admin, path, "Start", adminToken, period)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostFiscalReviewer(admin, path, "", period, adminId)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostFiscalReviewer(admin, path, adminToken, "2040-13", adminId)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(path + "?handler=Reviewer", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["__RequestVerificationToken"] = adminToken,
                ["competencia"] = period, ["reviewerId"] = "invalid" }))).StatusCode);

        Guid routineId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var service = scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>();
            await service.PlanAsync(adminId, clientId, month, memberId, new DateOnly(2040, 3, 20), default);
            routineId = await db.Set<FiscalRoutine>().Where(row => row.ClientId == clientId && row.Period == month)
                .Select(row => row.Id).SingleAsync();
            var foreignId = await db.TeamMembers.Where(member => member.Email == "foreign@example.com")
                .Select(member => member.Id).SingleAsync();
            await Assert.ThrowsAsync<DomainValidationException>(() => service.AssignReviewerAsync(adminId, clientId, month, foreignId, default));
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => service.AssignReviewerAsync(foreignId, clientId, month, adminId, default));
            var otherId = await db.Clients.Where(client => client.LegalName == "Outra empresa fiscal")
                .Select(client => client.Id).SingleAsync();
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => service.AssignReviewerAsync(memberId, otherId, month, adminId, default));
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await PostFiscalReviewer(admin, path, adminToken, period, Guid.Empty)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostFiscalReviewer(admin, path, adminToken, period, Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostFiscalReviewer(admin, path, adminToken, period, memberId)).StatusCode);
        Assert.All(await Task.WhenAll(
            PostFiscalReviewer(admin, path, adminToken, period, adminId),
            PostFiscalReviewer(colleague, path, colleagueToken, period, adminId)),
            response => Assert.Equal(HttpStatusCode.Redirect, response.StatusCode));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var service = scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>();
            Assert.Equal(adminId, (await service.GetAsync(memberId, clientId, month, default)).Routine?.ReviewerId);
            Assert.Equal(1, await db.AuditEvents.CountAsync(row => row.ObjectId == routineId
                && row.Action == "fiscal_routine.reviewer_assigned"));
            await Assert.ThrowsAsync<DomainValidationException>(() => service.PlanAsync(adminId, clientId, month, adminId, null, default));
        }
        Assert.Contains("Revisor da liberação", WebUtility.HtmlDecode(await colleague.GetStringAsync(page)));
        Assert.Contains("Revisor atualizado", WebUtility.HtmlDecode(await admin.GetStringAsync(path + "/history?competencia=" + period)));

        Task<HttpResponseMessage> Complete(HttpClient browser, string token, FiscalRoutineStep step) =>
            PostFiscalRoutine(browser, path, "Complete", token, period, step.ToString());
        Assert.Equal(HttpStatusCode.BadRequest, (await Complete(admin, adminToken, FiscalRoutineStep.ReleaseForExternalProcessing)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Complete(colleague, colleagueToken, FiscalRoutineStep.ReviewDocuments)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Complete(colleague, colleagueToken, FiscalRoutineStep.ResolvePendingItems)).StatusCode);
        var awaiting = WebUtility.HtmlDecode(await colleague.GetStringAsync(page));
        Assert.Contains("Aguardando liberação pelo revisor designado", awaiting);
        Assert.DoesNotContain("name=\"step\"", awaiting);
        Assert.Equal(HttpStatusCode.Forbidden, (await Complete(colleague, colleagueToken, FiscalRoutineStep.ReleaseForExternalProcessing)).StatusCode);

        // Troca explícita do revisor e revalidação do perfil, atividade e atribuição.
        Assert.Equal(HttpStatusCode.Redirect, (await PostFiscalReviewer(admin, path, adminToken, period, null)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>();
            await service.PlanAsync(adminId, clientId, month, adminId, new DateOnly(2040, 3, 20), default);
        }
        Assert.Equal(HttpStatusCode.Redirect, (await PostFiscalReviewer(admin, path, adminToken, period, memberId)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Complete(admin, adminToken, FiscalRoutineStep.ReleaseForExternalProcessing)).StatusCode);
        foreach (var change in new[] { "viewer", "inactive" })
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var member = await db.TeamMembers.SingleAsync(row => row.Id == memberId);
            var role = member.Role;
            if (change == "viewer") db.Entry(member).Property(row => row.Role).CurrentValue = TeamRole.Viewer;
            if (change == "inactive") db.Entry(member).Property(row => row.IsActive).CurrentValue = false;
            await db.SaveChangesAsync();
            try
            {
                using var checkScope = factory.Services.CreateScope();
                var service = checkScope.ServiceProvider.GetRequiredService<IFiscalRoutineService>();
                await Assert.ThrowsAsync<DomainAuthorizationException>(() => service.CompleteAsync(memberId, clientId, month, FiscalRoutineStep.ReleaseForExternalProcessing, default));
                await Assert.ThrowsAsync<DomainValidationException>(() => service.AssignReviewerAsync(adminId, clientId, month, memberId, default));
                Assert.Contains("O revisor atual perdeu a permissão", WebUtility.HtmlDecode(await admin.GetStringAsync(page)));
            }
            finally
            {
                db.Entry(member).Property(row => row.Role).CurrentValue = role;
                db.Entry(member).Property(row => row.IsActive).CurrentValue = true;
                await db.SaveChangesAsync();
            }
        }
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var actor = await db.TeamMembers.SingleAsync(row => row.Id == adminId);
            var client = await db.Clients.Include(row => row.Assignments).SingleAsync(row => row.Id == clientId);
            var reviewer = new TeamMember(client.OfficeId, "revoked-reviewer@example.com",
                "Revisor com acesso revogado", TeamRole.Analyst, DateTimeOffset.UtcNow);
            db.TeamMembers.Add(reviewer);
            db.ClientAssignments.Add(client.AssignMember(actor, reviewer, DateTimeOffset.UtcNow)!);
            await db.SaveChangesAsync();
            await scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>()
                .AssignReviewerAsync(adminId, clientId, month, reviewer.Id, default);
            client.RevokeMember(actor, reviewer, DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
            try
            {
                using var checkScope = factory.Services.CreateScope();
                var service = checkScope.ServiceProvider.GetRequiredService<IFiscalRoutineService>();
                await Assert.ThrowsAsync<DomainAuthorizationException>(() => service.CompleteAsync(reviewer.Id,
                    clientId, month, FiscalRoutineStep.ReleaseForExternalProcessing, default));
                await Assert.ThrowsAsync<DomainValidationException>(() => service.AssignReviewerAsync(adminId,
                    clientId, month, reviewer.Id, default));
                Assert.Contains("O revisor atual perdeu a permissão", WebUtility.HtmlDecode(await admin.GetStringAsync(page)));
            }
            finally
            {
                // Um novo vínculo preserva a revogação anterior; o histórico nunca é reativado.
                db.ClientAssignments.Add(client.AssignMember(actor, reviewer, DateTimeOffset.UtcNow)!);
                await db.SaveChangesAsync();
            }
            var history = await db.ClientAssignments.Where(row => row.ClientId == clientId
                && row.UserId == reviewer.Id).ToArrayAsync();
            Assert.Equal(2, history.Length);
            Assert.Single(history, row => row.RevokedAt is null);
            Assert.Single(history, row => row.RevokedAt is not null);
        }
        Assert.Equal(HttpStatusCode.Redirect, (await PostFiscalReviewer(admin, path, adminToken, period, null)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>()
                .PlanAsync(adminId, clientId, month, memberId, new DateOnly(2040, 3, 20), default);
        Assert.Equal(HttpStatusCode.Redirect, (await PostFiscalReviewer(admin, path, adminToken, period, adminId)).StatusCode);

        var pendingId = Guid.NewGuid();
        await using (var scope = factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>()
                .OpenPendingItemAsync(memberId, clientId, month, pendingId, "Conferência final", default);
        Assert.Equal(HttpStatusCode.BadRequest, (await Complete(admin, adminToken, FiscalRoutineStep.ReleaseForExternalProcessing)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>()
                .ResolvePendingItemAsync(memberId, clientId, month, pendingId, default);
        Assert.All(await Task.WhenAll(Complete(admin, adminToken, FiscalRoutineStep.ReleaseForExternalProcessing),
            Complete(admin, adminToken, FiscalRoutineStep.ReleaseForExternalProcessing)),
            response => Assert.Equal(HttpStatusCode.Redirect, response.StatusCode));
        Assert.Equal(HttpStatusCode.BadRequest, (await PostFiscalReviewer(admin, path, adminToken, period, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await PostFiscalReviewer(admin, path, adminToken, period, adminId)).StatusCode);
        Assert.DoesNotContain("Salvar revisor", await admin.GetStringAsync(page));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var row = await db.Set<FiscalRoutine>().SingleAsync(item => item.Id == routineId);
            Assert.True(row.IsComplete);
            Assert.Equal(adminId, row.ReviewerId);
            Assert.Equal(memberId, row.AssigneeId);
            var completionEvents = await db.AuditEvents.Where(item => item.ObjectId == routineId
                && item.Action == "fiscal_routine.step_completed").ToArrayAsync();
            Assert.Single(completionEvents, item => item.MetadataJson.Contains("ReleaseForExternalProcessing", StringComparison.Ordinal));
            var reviewerEvents = await db.AuditEvents.Where(item => item.ObjectId == routineId
                && item.Action == "fiscal_routine.reviewer_assigned").ToArrayAsync();
            Assert.Equal(6, reviewerEvents.Length);
            Assert.All(reviewerEvents, entry => Assert.Contains("previousReviewerId", entry.MetadataJson));
        }
    }

    private static Task<HttpResponseMessage> PostFiscalReviewer(HttpClient browser, string path, string token,
        string period, Guid? reviewerId) => browser.PostAsync(path + "?handler=Reviewer", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["__RequestVerificationToken"] = token, ["competencia"] = period,
                ["reviewerId"] = reviewerId?.ToString() ?? "" }));
}

