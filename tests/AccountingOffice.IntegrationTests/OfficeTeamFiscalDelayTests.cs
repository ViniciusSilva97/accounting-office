using System.Net;
using System.Text.RegularExpressions;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    private static async Task VerifyFiscalDelayJustifications(AccountingOfficeApiFactory factory,
        HttpClient admin, HttpClient colleague, Guid clientId, Guid adminId, Guid memberId)
    {
        const string period = "2028-01";
        const string reason = "Aguardando <b>documentos fictícios</b> para conferir.";
        var path = $"/clients/{clientId}/fiscal-routine";
        var history = path + "/history?competencia=" + period;
        var now = new DateTimeOffset(2026, 12, 1, 1, 0, 0, TimeSpan.Zero);
        factory.Clock.FixedNow = now;
        try
        {
            Guid otherId;
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var service = scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>();
                for (var month = 1; month <= 5; month++)
                    await service.StartAsync(adminId, clientId, new DateOnly(2028, month, 1), default);
                await service.PlanAsync(adminId, clientId, new DateOnly(2028, 1, 1), memberId, new DateOnly(2026, 11, 29), default);
                await service.CompleteAsync(adminId, clientId, new DateOnly(2028, 1, 1), FiscalRoutineStep.ReviewDocuments, default);
                await service.OpenPendingItemAsync(adminId, clientId, new DateOnly(2028, 1, 1),
                    Guid.NewGuid(), "Pendência fictícia em aberto", default);
                await service.PlanAsync(adminId, clientId, new DateOnly(2028, 2, 1), null, new DateOnly(2026, 11, 30), default);
                await service.PlanAsync(adminId, clientId, new DateOnly(2028, 4, 1), null, new DateOnly(2026, 12, 2), default);
                await service.PlanAsync(adminId, clientId, new DateOnly(2028, 5, 1), null, new DateOnly(2026, 11, 29), default);
                foreach (var step in Enum.GetValues<FiscalRoutineStep>())
                    await service.CompleteAsync(adminId, clientId, new DateOnly(2028, 5, 1), step, default);
                otherId = await scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>().Clients
                    .Where(client => client.LegalName == "Outra empresa fiscal").Select(client => client.Id).SingleAsync();
            }

            var page = await colleague.GetStringAsync(path + "?competencia=" + period);
            Assert.Contains("Registrar justificativa", page);
            var token = ExtractAntiforgeryToken(page);
            var justificationId = Guid.Parse(Regex.Match(page,
                "name=\"justificationId\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
            Assert.Equal(HttpStatusCode.BadRequest,
                (await PostDelayJustification(colleague, path, "", period, justificationId, reason)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,
                (await PostDelayJustification(colleague, path, token, period, Guid.Empty, reason)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,
                (await PostDelayJustification(colleague, path, token, period, Guid.NewGuid(), "   ")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await PostDelayJustification(colleague, path, token,
                period, Guid.NewGuid(), new string('a', FiscalDelayJustification.MaxReasonLength + 1))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await PostDelayJustification(colleague,
                $"/clients/{otherId}/fiscal-routine", token, period, Guid.NewGuid(), reason)).StatusCode);
            foreach (var month in new[] { "2028-02", "2028-03", "2028-04", "2028-05" })
                Assert.Equal(HttpStatusCode.BadRequest,
                    (await PostDelayJustification(colleague, path, token, month, Guid.NewGuid(), reason)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound,
                (await PostDelayJustification(colleague, path, token, "2028-06", Guid.NewGuid(), reason)).StatusCode);
            Assert.All(await Task.WhenAll(
                PostDelayJustification(colleague, path, token, period, justificationId, reason),
                PostDelayJustification(colleague, path, token, period, justificationId, "  " + reason + "  ")),
                response => Assert.Equal(HttpStatusCode.Redirect, response.StatusCode));
            Assert.Equal(HttpStatusCode.Conflict,
                (await PostDelayJustification(colleague, path, token, period, justificationId, "Outro motivo.")).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict,
                (await PostDelayJustification(colleague, path, token, "2028-02", justificationId, reason)).StatusCode);
            var adminToken = ExtractAntiforgeryToken(await admin.GetStringAsync(path + "?competencia=" + period));
            Assert.Equal(HttpStatusCode.Conflict,
                (await PostDelayJustification(admin, path, adminToken, period, justificationId, reason)).StatusCode);

            var recorded = await colleague.GetStringAsync(path + "?competencia=" + period);
            Assert.Contains("Aguardando &lt;b&gt;documentos fict", recorded);
            Assert.DoesNotContain("<b>documentos", recorded);
            Assert.Contains("30/11/2026 22:00", recorded);
            Assert.Contains("Colega fictício", WebUtility.HtmlDecode(recorded));
            var auditHtml = WebUtility.HtmlDecode(await colleague.GetStringAsync(history));
            Assert.Contains("Atraso justificado", auditHtml);
            Assert.Contains(reason, auditHtml);
            Assert.Contains("Prazo interno 29/11/2026", auditHtml);

            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
                var item = await db.Set<FiscalDelayJustification>().SingleAsync(row => row.Id == justificationId);
                Assert.Equal(memberId, item.RecordedById);
                Assert.Equal(new DateOnly(2026, 11, 29), item.DueDate);
                var routine = await db.Set<FiscalRoutine>().SingleAsync(row => row.Id == item.RoutineId);
                Assert.Equal(1, routine.CompletedSteps);
                Assert.Equal(memberId, routine.AssigneeId);
                Assert.Equal(new DateOnly(2026, 11, 29), routine.DueDate);
                Assert.Null((await db.Set<FiscalPendingItem>().SingleAsync(row => row.RoutineId == routine.Id)).ResolvedAt);
                var events = await db.AuditEvents.Where(row => row.ObjectId == routine.Id
                    && row.Action == "fiscal_routine.delay_justified").ToListAsync();
                Assert.Single(events);
                Assert.DoesNotContain(reason, events[0].MetadataJson);
                await scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>()
                    .PlanAsync(adminId, clientId, new DateOnly(2028, 1, 1), memberId, new DateOnly(2026, 12, 2), default);
            }
            Assert.Equal(HttpStatusCode.Redirect,
                (await PostDelayJustification(colleague, path, token, period, justificationId, reason)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,
                (await PostDelayJustification(colleague, path, token, period, Guid.NewGuid(), reason)).StatusCode);
            Assert.Contains("Prazo interno 29/11/2026", WebUtility.HtmlDecode(await admin.GetStringAsync(history)));

            await using (var scope = factory.Services.CreateAsyncScope())
                await scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>()
                    .PlanAsync(adminId, clientId, new DateOnly(2028, 1, 1), memberId, new DateOnly(2026, 11, 28), default);
            for (var index = 0; index < 5; index++)
            {
                factory.Clock.FixedNow = now.AddMinutes(index + 1);
                Assert.Equal(HttpStatusCode.Redirect, (await PostDelayJustification(admin, path, adminToken,
                    period, Guid.NewGuid(), $"Complemento fictício {index}")).StatusCode);
            }
            Assert.DoesNotContain("documentos fict", await admin.GetStringAsync(path + "?competencia=" + period));
            Assert.Contains("documentos fict", await admin.GetStringAsync(history));

            // O dia só virou no escritório às 03h UTC.
            factory.Clock.FixedNow = new DateTimeOffset(2026, 12, 1, 3, 0, 0, TimeSpan.Zero);
            Assert.Equal(HttpStatusCode.Redirect, (await PostDelayJustification(colleague, path, token,
                "2028-02", Guid.NewGuid(), "Prazo passou no fuso do escritório.")).StatusCode);
            await VerifyJustificationImmutability(factory, justificationId, reason);
        }
        finally
        {
            factory.Clock.FixedNow = null;
        }
    }

    private static async Task VerifyJustificationImmutability(AccountingOfficeApiFactory factory, Guid id, string originalReason)
    {
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var item = await db.Set<FiscalDelayJustification>().SingleAsync(row => row.Id == id);
            db.Entry(item).Property(row => row.Reason).CurrentValue = "Alteração proibida";
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var item = await db.Set<FiscalDelayJustification>().SingleAsync(row => row.Id == id);
            db.Remove(item);
            Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        }
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            Assert.Equal(originalReason, (await db.Set<FiscalDelayJustification>().SingleAsync(row => row.Id == id)).Reason);
        }
    }

    private static Task<HttpResponseMessage> PostDelayJustification(HttpClient browser, string path, string token,
        string period, Guid justificationId, string? reason) =>
        browser.PostAsync(path + "?handler=JustifyDelay", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["competencia"] = period,
            ["justificationId"] = justificationId.ToString(),
            ["reason"] = reason ?? "",
        }));
}
