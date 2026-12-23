using System.Net;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Accounting;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Accounting_month_tracks_pending_items_and_records_the_reviewer()
    {
        await using var scenario = await OfficeScenario.CreateAsync(withOtherClient: false);
        var path = $"/clients/{scenario.ClientId}/accounting-month";
        const string period = "2026-12";
        var page = await scenario.Colleague.GetStringAsync(path + "?competencia=" + period);
        var token = ExtractAntiforgeryToken(page);

        Task<HttpResponseMessage> Post(string handler, params (string Name, string Value)[] fields)
        {
            var data = fields.ToDictionary(field => field.Name, field => field.Value);
            data["competencia"] = period;
            data["__RequestVerificationToken"] = token;
            return scenario.Colleague.PostAsync($"{path}?handler={handler}", new FormUrlEncodedContent(data));
        }

        var opens = await Task.WhenAll(Post("Open"), Post("Open"));
        foreach (var response in opens)
        {
            using (response)
                Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        }

        using var incompleteReview = await Post("Review");
        Assert.Equal(HttpStatusCode.OK, incompleteReview.StatusCode);
        Assert.Contains("Conclua o checklist", WebUtility.HtmlDecode(await incompleteReview.Content.ReadAsStringAsync()));
        foreach (var check in new[] { "Documents", "Bank", "Balances" })
        {
            using var checkedItem = await Post("Checklist", ("item", check), ("completed", "true"));
            Assert.Equal(HttpStatusCode.Redirect, checkedItem.StatusCode);
        }
        using var added = await Post("AddItem", ("title", "Conferir extrato fictício"));
        using var replayed = await Post("AddItem", ("title", "Conferir extrato fictício"));
        Assert.Equal(HttpStatusCode.Redirect, added.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, replayed.StatusCode);
        using var blocked = await Post("Review");
        Assert.Equal(HttpStatusCode.OK, blocked.StatusCode);

        await using var scope = scenario.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var pending = await db.Set<AccountingMonthItem>().AsNoTracking().SingleAsync(row => row.ClientId == scenario.ClientId);
        using var resolved = await Post("ResolveItem", ("itemId", pending.Id.ToString()));
        Assert.Equal(HttpStatusCode.Redirect, resolved.StatusCode);
        var client = await db.Clients.SingleAsync(row => row.Id == scenario.ClientId);
        var actor = await db.TeamMembers.SingleAsync(row => row.Id == scenario.MemberId);
        var document = ClientDocument.Create(client.OfficeId, client.Id, ClientDocumentActorKind.OfficeMember,
            actor.Id, "Extrato de teste", ClientDocumentCategory.Financial, new DateOnly(2026, 12, 1),
            EvidenceFile(), scenario.Factory.Clock.UtcNow);
        db.ClientDocuments.Add(document);
        await db.SaveChangesAsync();
        var firstVersion = document.Versions.Single().Id;
        var firstEvidence = Guid.NewGuid();
        Task<HttpResponseMessage> LinkEvidence(Guid evidenceId, Guid versionId) =>
            Post("LinkEvidence", ("evidenceId", evidenceId.ToString()), ("versionId", versionId.ToString()));
        using var linked = await LinkEvidence(firstEvidence, firstVersion);
        Assert.Equal(HttpStatusCode.Redirect, linked.StatusCode);

        document.AddOfficeVersion(actor, EvidenceFile(), scenario.Factory.Clock.UtcNow);
        var documents = scope.ServiceProvider.GetRequiredService<IClientDocumentRepository>();
        var secondVersion = document.Versions.Single(version => version.Number == 2);
        documents.AddVersion(secondVersion);
        documents.AddActivity(document.Activities.Last());
        await db.SaveChangesAsync();
        var bound = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(path + "?competencia=" + period));
        Assert.Contains($"versionId={firstVersion}", bound);
        using var removed = await Post("RemoveEvidence", ("evidenceId", firstEvidence.ToString()));
        Assert.Equal(HttpStatusCode.Redirect, removed.StatusCode);
        using var evidenceReplay = await LinkEvidence(firstEvidence, firstVersion);
        Assert.Equal(HttpStatusCode.Redirect, evidenceReplay.StatusCode);
        var secondEvidence = Guid.NewGuid();
        using var addedSecond = await LinkEvidence(secondEvidence, secondVersion.Id);
        Assert.Equal(HttpStatusCode.Redirect, addedSecond.StatusCode);

        using var reviewed = await Post("Review");
        Assert.Equal(HttpStatusCode.Redirect, reviewed.StatusCode);
        using var repeatedReview = await Post("Review");
        Assert.Equal(HttpStatusCode.Redirect, repeatedReview.StatusCode);
        using var afterReview = await Post("Checklist", ("item", "Bank"), ("completed", "false"));
        Assert.Equal(HttpStatusCode.OK, afterReview.StatusCode);
        Assert.Contains("já foi revisada", WebUtility.HtmlDecode(await afterReview.Content.ReadAsStringAsync()));

        var month = await db.Set<AccountingMonth>().AsNoTracking().SingleAsync(row => row.ClientId == scenario.ClientId);
        Assert.Equal(new DateOnly(2026, 12, 1), month.Period);
        Assert.Equal(AccountingChecklist.All, month.Checklist);
        Assert.Equal(scenario.MemberId, month.ReviewedById);
        Assert.NotNull(month.ReviewedAt);
        using var removalAfterReview = await Post("RemoveEvidence", ("evidenceId", secondEvidence.ToString()));
        Assert.Equal(HttpStatusCode.OK, removalAfterReview.StatusCode);
        Assert.Contains("já foi revisada", WebUtility.HtmlDecode(await removalAfterReview.Content.ReadAsStringAsync()));
        var evidence = await db.Set<AccountingMonthEvidence>().AsNoTracking()
            .Where(row => row.ClientId == scenario.ClientId).ToArrayAsync();
        Assert.Equal(2, evidence.Length);
        Assert.NotNull(evidence.Single(row => row.Id == firstEvidence).RemovedAt);
        Assert.Equal(secondVersion.Id, evidence.Single(row => row.RemovedAt == null).VersionId);
        page = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(path + "?competencia=" + period));
        Assert.Contains("Revisada por", page);
        Assert.Contains("Conferir extrato fictício", page);

        using var portal = await AppointmentPortalBrowserAsync(scenario.Factory, scenario.ClientId, scenario.ContactId);
        using var denied = await portal.GetAsync(path + "?competencia=" + period);
        Assert.Contains(denied.StatusCode, new[] { HttpStatusCode.Redirect, HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden });
    }
}
